import express from "express";
import { Arca } from "@arcasdk/core";
import fs from "fs";
import path from "path";
import os from "os";
import tls from "tls";

// Configurar cipher list de OpenSSL para permitir SECLEVEL=1.
// AFIP/ARCA en producción (servicios1.afip.gov.ar / wsaa.afip.gov.ar) utiliza cipher suites DHE
// con llaves Diffie-Hellman de 1024 bits, lo cual es rechazado por defecto en OpenSSL 3.0+ (Node.js 17+)
// bajo SECLEVEL=2 provocando el error "dh key too small" (EPROTO).
if (tls.DEFAULT_CIPHERS && !tls.DEFAULT_CIPHERS.includes("@SECLEVEL=1")) {
  tls.DEFAULT_CIPHERS += ":@SECLEVEL=1";
}

const app = express();
app.use(express.json());

class HttpError extends Error {
  constructor(public status: number, message: string) {
    super(message);
  }
}

/**
 * Resuelve un certificado/clave que puede venir como contenido PEM directo o como ruta de archivo
 * (absoluta, relativa al cwd, a la raíz del monorepo o al directorio padre).
 */
function resolverPem(valor: string, marcadores: string[], descripcion: string): string {
  if (marcadores.some((m) => valor.includes(m))) {
    return valor;
  }
  const candidatos = [
    valor,
    path.resolve(process.cwd(), "../../", valor),
    path.resolve(process.cwd(), "../", valor),
  ];
  const ruta = candidatos.find((c) => fs.existsSync(c)) ?? valor;
  try {
    return fs.readFileSync(ruta, "utf8");
  } catch (err: any) {
    throw new HttpError(400, `No se pudo leer el archivo de ${descripcion} en la ruta: ${valor}. Error: ${err.message}`);
  }
}

function crearArca(body: any): { arca: Arca; cuit: string } {
  const { cuit, cert, key, production } = body ?? {};
  if (!cuit || !cert || !key) {
    throw new HttpError(400, "Faltan parámetros requeridos: cuit, cert, key");
  }
  const certContent = resolverPem(cert, ["-----BEGIN CERTIFICATE-----"], "certificado");
  const keyContent = resolverPem(key, ["-----BEGIN PRIVATE KEY-----", "-----BEGIN RSA PRIVATE KEY-----"], "clave privada");

  // Ruta de persistencia absoluta de los tickets de AFIP (WSAA)
  const ticketPath = process.env.AFIP_TICKET_PATH || path.resolve(os.homedir(), ".tonisoft", "tickets");

  const arca = new Arca({
    cuit: Number(cuit),
    cert: certContent,
    key: keyContent,
    production: !!production,
    ticketPath,
  });
  return { arca, cuit: String(cuit) };
}

function enteroRequerido(valor: any, nombre: string): number {
  const n = Number(valor);
  if (!Number.isInteger(n) || n < 0) {
    throw new HttpError(400, `Parámetro inválido: ${nombre}`);
  }
  return n;
}

/**
 * Mutex por (CUIT, punto de venta, tipo de comprobante).
 *
 * Toda operación contra AFIP para una misma numeración se ejecuta en serie. Si el backend abandona
 * una solicitud por timeout, la operación sigue en curso aquí y la siguiente (consulta de último
 * número, reconciliación o nueva emisión) espera a que termine. Así nunca se consulta el último
 * número mientras hay una autorización en vuelo para ese mismo talonario.
 */
const colas = new Map<string, Promise<unknown>>();

function enSerie<T>(clave: string, tarea: () => Promise<T>): Promise<T> {
  const anterior = colas.get(clave) ?? Promise.resolve();
  const actual = anterior.catch(() => undefined).then(tarea);
  const marcador = actual.catch(() => undefined);
  colas.set(clave, marcador);
  marcador.then(() => {
    if (colas.get(clave) === marcador) {
      colas.delete(clave);
    }
  });
  return actual;
}

const claveTalonario = (cuit: string, ptoVta: number, cbteTipo: number) => `${cuit}|${ptoVta}|${cbteTipo}`;

/**
 * Consulta el último número autorizado. Lanza si AFIP devuelve errores o no informa un número,
 * para no confundir un fallo de consulta con "talonario vacío" (el SDK devuelve 0 en ese caso).
 */
async function obtenerUltimoAutorizado(arca: Arca, ptoVta: number, cbteTipo: number): Promise<number> {
  const ultimo: any = await arca.electronicBillingService.getLastVoucher(ptoVta, cbteTipo);
  const errores = ultimo?.errors?.err ?? [];
  if (errores.length > 0) {
    throw new Error(
      "Error consultando último comprobante autorizado: " +
        errores.map((e: any) => `[Error ${e.code ?? e.Code}] ${e.msg ?? e.Msg}`).join("; ")
    );
  }
  const numero = Number(ultimo?.cbteNro);
  if (!Number.isInteger(numero) || numero < 0) {
    throw new Error("AFIP no informó el último número de comprobante autorizado.");
  }
  return numero;
}

function responderError(res: express.Response, error: any, contexto: string) {
  if (error instanceof HttpError) {
    return res.status(error.status).json({ success: false, error: error.message, resultadoCierto: true });
  }
  console.error(`[Sidecar] Error en ${contexto}:`, error);
  // resultadoCierto=false: no hay certeza de lo ocurrido en AFIP (timeout, red, SOAP, WSAA...).
  return res.status(500).json({
    success: false,
    error: error?.message || "Error de comunicación con ARCA/AFIP",
    code: error?.code ?? null,
    details: error?.details ?? null,
    resultadoCierto: false,
  });
}

/** Texto recortado o null si viene ausente o vacío. */
function texto(valor: any): string | null {
  if (valor === undefined || valor === null) {
    return null;
  }
  const t = String(valor).trim();
  return t.length > 0 ? t : null;
}

/** El SOAP devuelve un elemento repetido como objeto único (1 ocurrencia) o como array (2 o más). */
function comoArray(valor: any): any[] {
  if (valor === undefined || valor === null) {
    return [];
  }
  return Array.isArray(valor) ? valor : [valor];
}

/** Mensajes de un nodo de error de la constancia (`error` puede ser string o string[], más `mensaje`). */
function mensajesDeError(nodo: any): string[] {
  if (nodo === undefined || nodo === null) {
    return [];
  }
  if (typeof nodo === "string") {
    return [nodo.trim()].filter((m) => m.length > 0);
  }
  return [...comoArray(nodo.error), nodo.mensaje]
    .map((m) => texto(m))
    .filter((m): m is string => m !== null);
}

/**
 * Aplana la respuesta de `getTaxpayerDetails` (ws_sr_constancia_inscripcion) sin interpretarla (PA-03).
 *
 * La condición de IVA se deduce en el backend C# a partir de `idImpuestosActivos` y `esMonotributista`;
 * aquí solo se normalizan tipos: objeto único o array siempre como array, strings recortados.
 * El SDK solo conserva `errorConstancia` (descarta errorMonotributo/errorRegimenGeneral), pero se leen
 * los tres por si una versión futura los expone. Si faltan `datosGenerales` pero hay otros datos, la
 * persona existe y `errores` lleva las advertencias; el caso "sin ningún dato" lo resuelve el endpoint.
 */
function aplanarContribuyente(info: any) {
  const generales = info?.datosGenerales ?? {};
  const domicilio = generales.domicilioFiscal;

  const impuestosGenerales = comoArray(info?.datosRegimenGeneral?.impuesto);
  // estadoImpuesto "AC" = activo; otros valores (p. ej. "BA" baja) se descartan.
  const idImpuestosActivos = impuestosGenerales
    .filter((i) => texto(i?.estadoImpuesto)?.toUpperCase() === "AC")
    .map((i) => Number(i.idImpuesto))
    .filter((id) => Number.isInteger(id));

  const monotributo = info?.datosMonotributo;
  const esMonotributista =
    monotributo !== undefined &&
    monotributo !== null &&
    (monotributo.categoriaMonotributo != null || comoArray(monotributo.impuesto).length > 0);

  return {
    tipoPersona: texto(info?.tipoPersona ?? generales.tipoPersona),
    estadoClave: texto(info?.estadoClave ?? generales.estadoClave),
    razonSocial: texto(generales.razonSocial),
    nombre: texto(generales.nombre),
    apellido: texto(generales.apellido),
    domicilioFiscal: domicilio
      ? {
          direccion: texto(domicilio.direccion),
          localidad: texto(domicilio.localidad),
          codigoPostal: texto(domicilio.codPostal),
          provincia: texto(domicilio.descripcionProvincia),
        }
      : null,
    idImpuestosActivos,
    esMonotributista,
    errores: [
      ...mensajesDeError(info?.errorConstancia),
      ...mensajesDeError(info?.errorRegimenGeneral),
      ...mensajesDeError(info?.errorMonotributo),
    ],
  };
}

// Endpoint de estado del servicio
app.get("/health", (req, res) => {
  res.json({ status: "UP", service: "AFIP Billing Sidecar" });
});

/**
 * Solicita el CAE de un comprobante con número explícito (voucher.CbteDesde).
 *
 * Si el número no es el próximo a autorizar, AFIP rechaza la solicitud: nunca se autoriza un
 * número distinto del que el backend reservó, lo que permite reconciliar de forma segura.
 */
app.post("/v1/facturar", async (req, res) => {
  try {
    const { voucher } = req.body ?? {};
    if (!voucher) {
      throw new HttpError(400, "Faltan parámetros requeridos: voucher");
    }
    const { arca, cuit } = crearArca(req.body);
    const ptoVta = enteroRequerido(voucher.PtoVta, "voucher.PtoVta");
    const cbteTipo = enteroRequerido(voucher.CbteTipo, "voucher.CbteTipo");
    const numero = enteroRequerido(voucher.CbteDesde, "voucher.CbteDesde");
    if (numero < 1 || (voucher.CbteHasta !== undefined && Number(voucher.CbteHasta) !== numero)) {
      throw new HttpError(400, "voucher.CbteDesde debe ser >= 1 e igual a voucher.CbteHasta");
    }

    // Fecha actual en YYYYMMDD (zona horaria de Argentina) por defecto
    const parsedArDate = new Date(new Date().toLocaleString("en-US", { timeZone: "America/Argentina/Buenos_Aires" }));
    const cbteFchDefault =
      `${parsedArDate.getFullYear()}` +
      `${String(parsedArDate.getMonth() + 1).padStart(2, "0")}` +
      `${String(parsedArDate.getDate()).padStart(2, "0")}`;

    // Condición IVA Receptor por defecto si no viene dada (RG 5616 de AFIP)
    let condicionIvaReceptorId = voucher.CondicionIVAReceptorId;
    if (condicionIvaReceptorId === undefined) {
      condicionIvaReceptorId = voucher.DocTipo === 80 ? 1 : 5;
    }

    console.info(`[Sidecar] Solicitando CAE N° ${numero} (PtoVta ${ptoVta}, Tipo ${cbteTipo}) para CUIT ${cuit}...`);

    const result = await enSerie(claveTalonario(cuit, ptoVta, cbteTipo), () =>
      arca.electronicBillingService.createVoucher({
        CantReg: 1,
        MonId: "PES",
        MonCotiz: 1,
        CbteFch: cbteFchDefault,
        CondicionIVAReceptorId: condicionIvaReceptorId,
        ...voucher,
        CbteDesde: numero,
        CbteHasta: numero,
      })
    );

    const det = result.response.FeDetResp?.FECAEDetResponse?.[0];

    if (!result.cae) {
      const errors = result.response.Errors?.Err || [];
      const observations = det?.Observaciones?.Obs || [];

      const errorMsg =
        errors.map((e: any) => `[Error ${e.Code}] ${e.Msg}`).join("; ") ||
        observations.map((o: any) => `[Obs ${o.Code}] ${o.Msg}`).join("; ") ||
        "Comprobante rechazado por AFIP sin detalles.";
      const codes = [...errors, ...observations].map((x: any) => String(x.Code));

      console.warn(`[Sidecar] Comprobante N° ${numero} rechazado por AFIP: ${errorMsg}`);

      // resultadoCierto=true: AFIP contestó y el número NO quedó autorizado.
      return res.status(400).json({
        success: false,
        error: errorMsg,
        code: codes[0] ?? null,
        codes,
        details: { errors, observations },
        resultadoCierto: true,
      });
    }

    const numeroAutorizado = Number(det?.CbteDesde ?? numero);
    console.info(`[Sidecar] Comprobante autorizado. CAE: ${result.cae}, Número: ${numeroAutorizado}`);

    return res.json({
      success: true,
      cae: result.cae,
      caeVencimiento: result.caeFchVto, // Formato YYYYMMDD
      numeroComprobante: numeroAutorizado,
      resultadoCierto: true,
    });
  } catch (error: any) {
    return responderError(res, error, "facturación");
  }
});

// Último número autorizado para un punto de venta y tipo de comprobante
app.post("/v1/ultimo-autorizado", async (req, res) => {
  try {
    const { arca, cuit } = crearArca(req.body);
    const ptoVta = enteroRequerido(req.body.ptoVta, "ptoVta");
    const cbteTipo = enteroRequerido(req.body.cbteTipo, "cbteTipo");

    const numero = await enSerie(claveTalonario(cuit, ptoVta, cbteTipo), () =>
      obtenerUltimoAutorizado(arca, ptoVta, cbteTipo)
    );
    return res.json({ success: true, numero });
  } catch (error: any) {
    return responderError(res, error, "consulta de último autorizado");
  }
});

/**
 * Consulta si un número concreto está autorizado en AFIP y devuelve sus datos.
 *
 * Primero se compara contra el último autorizado: si el número es mayor, no existe. Si no, se
 * exige que FECompConsultar devuelva el comprobante; un resultado vacío se trata como error
 * (indeterminado) y nunca como "no existe", porque el SDK devuelve null también ante fallos.
 */
app.post("/v1/consultar-comprobante", async (req, res) => {
  try {
    const { arca, cuit } = crearArca(req.body);
    const ptoVta = enteroRequerido(req.body.ptoVta, "ptoVta");
    const cbteTipo = enteroRequerido(req.body.cbteTipo, "cbteTipo");
    const numero = enteroRequerido(req.body.numero, "numero");

    const resultado = await enSerie(claveTalonario(cuit, ptoVta, cbteTipo), async () => {
      const ultimo = await obtenerUltimoAutorizado(arca, ptoVta, cbteTipo);
      if (numero > ultimo) {
        return { existe: false, ultimo };
      }
      const info: any = await arca.electronicBillingService.getVoucherInfo(numero, ptoVta, cbteTipo);
      if (!info) {
        throw new Error(`AFIP no devolvió datos del comprobante N° ${numero} (último autorizado: ${ultimo}).`);
      }
      return {
        existe: true,
        ultimo,
        comprobante: {
          cae: info.codAutorizacion != null ? String(info.codAutorizacion) : null,
          caeVencimiento: info.fchVto != null ? String(info.fchVto) : null,
          resultado: info.resultado ?? null,
          impTotal: info.impTotal ?? null,
          docTipo: info.docTipo ?? null,
          docNro: info.docNro ?? null,
          cbteFch: info.cbteFch != null ? String(info.cbteFch) : null,
        },
      };
    });

    return res.json({ success: true, ...resultado });
  } catch (error: any) {
    return responderError(res, error, "consulta de comprobante");
  }
});

/**
 * Consulta el padrón de ARCA (constancia de inscripción) por CUIT y devuelve los datos aplanados.
 *
 * Es una lectura que no toca la numeración, por eso no usa `enSerie` (PA-04). Acepta el CUIT con o
 * sin guiones. "No encontrado" es una respuesta 200 con `encontrado: false`: el SDK devuelve null
 * cuando ARCA contesta que la persona no existe (código 602 / "no existe") o cuando la respuesta
 * trae solo `errorConstancia` sin datos. Cualquier otra falla (red, WSAA, SOAP) sale como 500.
 */
app.post("/v1/padron", async (req, res) => {
  try {
    const cuitConsultado = String(req.body?.cuitConsultado ?? "").replace(/\D/g, "");
    if (cuitConsultado.length !== 11) {
      throw new HttpError(400, "Parámetro inválido: cuitConsultado debe tener 11 dígitos");
    }
    const { arca, cuit } = crearArca(req.body);

    console.info(`[Sidecar] Consultando padrón del CUIT ${cuitConsultado} (representado: ${cuit})...`);

    const info: any = await arca.registerInscriptionProofService.getTaxpayerDetails(Number(cuitConsultado));
    if (!info) {
      console.info(`[Sidecar] Padrón: CUIT ${cuitConsultado} no encontrado.`);
      return res.json({
        success: true,
        encontrado: false,
        motivo: "ARCA no informa datos para el CUIT consultado.",
      });
    }

    return res.json({ success: true, encontrado: true, contribuyente: aplanarContribuyente(info) });
  } catch (error: any) {
    return responderError(res, error, "consulta de padrón");
  }
});

// Solo escucha en loopback: el backend lo invoca en localhost y ninguna terminal de la red
// local debe poder emitir comprobantes con el certificado del comercio.
const PORT = Number(process.env.PORT) || 8085;
const HOST = process.env.SIDECAR_HOST || "127.0.0.1";
app.listen(PORT, HOST, () => {
  console.log(`[Sidecar] AFIP Billing Sidecar activo en ${HOST}:${PORT}`);
});
