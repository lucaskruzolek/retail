using System.Windows;
using Retail.App.ViewModels.Caja;
using Retail.App.Views.Dialogs;
using Retail.Application.DTOs.Caja;

namespace Retail.App.Services;

public class CajaDialogService : ICajaDialogService
{
    private readonly IAvisoFlotanteService _avisos;

    public CajaDialogService(IAvisoFlotanteService? avisos = null)
    {
        _avisos = avisos ?? new AvisoFlotanteService();
    }

    public bool? MostrarDialogoApertura(out decimal saldoInicial)
    {
        saldoInicial = 0;
        var dialog = new AperturaTurnoDialog
        {
            Owner = System.Windows.Application.Current?.MainWindow
        };
        var result = dialog.ShowDialog();

        if (result == true && dialog.DataContext is AperturaTurnoViewModel vm)
        {
            saldoInicial = vm.SaldoInicial;
        }

        return result;
    }

    public MovimientoCajaDto? MostrarDialogoMovimiento(int idTurno)
    {
        var dialog = new MovimientoCajaDialog(idTurno)
        {
            Owner = System.Windows.Application.Current?.MainWindow
        };
        var result = dialog.ShowDialog();

        if (result == true && dialog.DataContext is MovimientoCajaViewModel vm)
        {
            return new MovimientoCajaDto
            {
                IdTurno = idTurno,
                IdUsuario = 0, // Lo completa el ViewModel con el dueño del turno (el diálogo no conoce la sesión).
                TipoMovimiento = vm.TipoMovimiento,
                Monto = vm.Monto,
                Concepto = vm.Concepto.Trim()
            };
        }

        return null;
    }

    public bool? MostrarDialogoArqueo(int idTurno, out decimal saldoDeclarado, out decimal montoRetenido)
    {
        saldoDeclarado = 0;
        montoRetenido = 0;

        var dialog = new ArqueoCiegoDialog(idTurno)
        {
            Owner = System.Windows.Application.Current?.MainWindow
        };
        var result = dialog.ShowDialog();

        if (result == true && dialog.DataContext is ArqueoCiegoViewModel vm)
        {
            saldoDeclarado = vm.SaldoDeclaradoEfectivo;
            montoRetenido = vm.MontoRetenidoEnCaja;
        }

        return result;
    }

    public void MostrarAviso(string mensaje, TipoAvisoFlotanteEnum tipo, TimeSpan? duracion = null)
    {
        _avisos.Mostrar(mensaje, tipo, duracion);
    }

    public void MostrarInformacion(string titulo, string mensaje)
    {
        System.Windows.MessageBox.Show(mensaje, titulo, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    public void MostrarError(string titulo, string mensaje)
    {
        System.Windows.MessageBox.Show(mensaje, titulo, MessageBoxButton.OK, MessageBoxImage.Error);
    }

    public void MostrarAdvertencia(string titulo, string mensaje)
    {
        System.Windows.MessageBox.Show(mensaje, titulo, MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
