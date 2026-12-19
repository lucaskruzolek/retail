using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Retail.App.ViewModels.Gastos;
using Retail.App.Views.Dialogs;
using Retail.Application.DTOs.Gastos;

namespace Retail.App.Services;

public class GastoDialogService : IGastoDialogService
{
    private readonly IServiceProvider _serviceProvider;

    public GastoDialogService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
    }

    public async Task<bool> AbrirFormularioNuevoAsync()
    {
        var vm = _serviceProvider.GetRequiredService<GastoFormViewModel>();
        await vm.CargarProveedoresAsync();
        vm.ConfigurarAlta();

        return Mostrar(vm);
    }

    public async Task<bool> AbrirFormularioEditarAsync(GastoDto gasto)
    {
        ArgumentNullException.ThrowIfNull(gasto);

        var vm = _serviceProvider.GetRequiredService<GastoFormViewModel>();
        await vm.CargarProveedoresAsync();
        vm.ConfigurarEdicion(gasto);

        return Mostrar(vm);
    }

    public async Task<bool> ConfirmarAnulacionAsync(string descripcion)
    {
        var resultado = MessageBox.Show(
            $"¿Está seguro que desea anular el gasto \"{descripcion}\"? Dejará de sumar en el tablero y en el monotributo.",
            "Confirmar anulación",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        return await Task.FromResult(resultado == MessageBoxResult.Yes);
    }

    private static bool Mostrar(GastoFormViewModel vm)
    {
        var dialog = new GastoFormDialog
        {
            DataContext = vm,
            Owner = System.Windows.Application.Current.MainWindow
        };

        return dialog.ShowDialog() == true && vm.DialogResult;
    }
}
