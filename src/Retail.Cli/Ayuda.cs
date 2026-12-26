namespace Retail.Cli;

internal static class Ayuda
{
    public static void Mostrar()
    {
        Console.WriteLine(
            """
            Retail.Cli - Administración de la base de datos de Retail POS (RF-23)

            Uso: Retail.Cli <comando> [argumento]

            Comandos:
              estado        Informa si la base está al día y si hay un Gerente activo.
              migrar        Actualiza el esquema de la base (la crea si no existe), con copia previa.
              inicializar   Crea la cuenta del primer Gerente (solo si no hay ninguno).
              cargar-diccionarios
                            Carga la taxonomía y los diccionarios de clasificación (términos, pares, marcas,
                            alias y prefijos). Solo agrega lo que falta: no modifica lo que el comercio editó.
              datos-demo    Carga un proveedor, categorías y marcas de demostración.
              historial-demo
                            Simula 6 meses de operación para demostrar los reportes. Solo en una base sin ventas ni
                            turnos de caja; requiere un Gerente. Ver scripts\iniciar-demo.ps1.
              backup        Copia completa y verificada de la base. La tarea programada diaria (21:00, como SYSTEM)
                            la ejecuta; se registra con scripts\registrar-tarea-backup.ps1 como administrador.
              restaurar <ruta.bak>
                            Reemplaza la base por una copia; exige usuario y contraseña de un Gerente de esa copia.
              cifrar-password
                            Pide la contraseña del login de SQL Server y muestra el valor cifrado (DPAPI, solo válido en
                            esta PC) para pegar en %ProgramData%\Retail\appsettings.local.json (BaseDeDatos:PasswordCifrada).
              actualizar    Busca una versión nueva del producto y la aplica (servidor: migra la base; terminal: espera
                            al servidor). Lo ejecuta la tarea programada como SYSTEM. Sale con 0 si no hay nada que
                            hacer o se aplicó, 3 si se posterga (se reintenta) y 1 si falla.
              actualizar --revertir
                            Vuelve a la versión instalada anterior (emergencia local; no se registra en la base).
              sincronizar   Actualiza la copia de la base en la nube con lo que cambió desde la última vez. Solo en la PC
                            servidor. La ejecuta una tarea programada cada 5 minutos, que se registra con
                            scripts\registrar-tarea-sincronizacion.ps1 como administrador.
              sincronizar --completo
                            Olvida lo ya subido y vuelve a subir todo.
              generar-tokens-nube
                            Crea la clave y los tokens de acceso a la nube (180 días) y los muestra una única vez.
              cifrar-token-nube
                            Pide el token de acceso a la nube y muestra el valor cifrado (DPAPI, solo válido en esta PC)
                            para pegar en %ProgramData%\Retail\appsettings.local.json (Nube:TokenCifrado).
              version       Muestra la versión del producto. No usa la base: es la prueba de humo del binario nuevo.
              ayuda         Muestra este mensaje.

            Instalación nueva: migrar, inicializar, cargar-diccionarios y, opcionalmente, datos-demo.
            En desarrollo: dotnet run --project src/Retail.Cli -- <comando>
            """);
    }
}
