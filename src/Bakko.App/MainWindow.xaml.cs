using System.ComponentModel;
using System.Windows;
using Bakko.App.Helpers;
using Bakko.App.ViewModels;

namespace Bakko.App;

/// <summary>
/// Minimizar ou fechar esconde a janela na área de notificação; o app só encerra
/// pelo menu "Sair" do ícone (ou quando o Windows desliga / o usuário sai da sessão).
/// </summary>
public partial class MainWindow : Window
{
    private readonly TrayIcon _tray = new();
    private WindowState _restoreState = WindowState.Normal;
    private bool _exitRequested;
    private bool _trayHintShown;

    public MainWindow()
    {
        InitializeComponent();
        _tray.OpenRequested += (_, _) => ShowFromTray();
        _tray.ExitRequested += (_, _) => ExitApplication();
    }

    /// <summary>Permite fechar de verdade (usado no "Sair" e no desligamento do Windows).</summary>
    public void AllowClose() => _exitRequested = true;

    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = _restoreState;

        // Traz para a frente mesmo que outra janela esteja em foco.
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);

        if (WindowState == WindowState.Minimized)
            HideToTray();
        else
            _restoreState = WindowState;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exitRequested)
        {
            e.Cancel = true;
            HideToTray();
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _tray.Dispose();
        base.OnClosed(e);
    }

    private void HideToTray()
    {
        Hide();

        if (_trayHintShown) return;
        _trayHintShown = true;
        _tray.ShowNotification(
            "O Bakko continua aberto",
            "Ele fica aqui na área de notificação. Clique no ícone para abrir, ou use o botão direito → Sair para encerrar.");
    }

    private void ExitApplication()
    {
        if (JobItemViewModel.RunningCount > 0)
        {
            ShowFromTray();
            var answer = MessageBox.Show(this,
                "Há um backup manual em andamento. Se sair agora, ele será interrompido.\n\nSair mesmo assim?",
                "Bakko", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes)
                return;
        }

        AllowClose();
        Close();
    }
}
