using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using Bakko.App.ViewModels;
using Bakko.Core;

namespace Bakko.App;

public partial class App : Application
{
    // Instância única por usuário: abrir o Bakko de novo só reexibe a janela que está na área de notificação.
    private const string InstanceMutexName = @"Local\Bakko.App.Instance";
    private const string ShowSignalName = @"Local\Bakko.App.Show";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _showSignal;
    private RegisteredWaitHandle? _showWait;

    protected override void OnStartup(StartupEventArgs e)
    {
        _instanceMutex = new Mutex(initiallyOwned: true, InstanceMutexName, out var isFirstInstance);
        if (!isFirstInstance)
        {
            SignalRunningInstance();
            Shutdown();
            return;
        }

        base.OnStartup(e);
        BakkoLog.Source = "app";
        System.Windows.Forms.Application.EnableVisualStyles();

        var culture = new CultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));

        DispatcherUnhandledException += (_, args) =>
        {
            BakkoLog.Error("Erro não tratado", args.Exception);
            MessageBox.Show(args.Exception.Message, "Bakko", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        try
        {
            BakkoPaths.EnsureCreated();
            AppServices.Database.Initialize();
        }
        catch (Exception ex)
        {
            BakkoLog.Error("Falha ao abrir a base de configuração", ex);
            MessageBox.Show($"Não foi possível abrir a base de configuração em\n{BakkoPaths.DatabasePath}\n\n{ex.Message}",
                "Bakko", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var window = new MainWindow { DataContext = new MainViewModel() };
        MainWindow = window;
        window.Show();

        ListenForShowRequests(window);
    }

    /// <summary>Desligar o Windows ou sair da sessão não pode ser barrado pelo "fechar = esconder".</summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        (MainWindow as MainWindow)?.AllowClose();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _showWait?.Unregister(null);
        _showSignal?.Dispose();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }

    private void ListenForShowRequests(MainWindow window)
    {
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignalName);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showSignal,
            (_, _) => Dispatcher.BeginInvoke(window.ShowFromTray), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    private static void SignalRunningInstance()
    {
        try
        {
            using var signal = EventWaitHandle.OpenExisting(ShowSignalName);
            signal.Set();
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            // A outra instância ainda está iniciando; ela vai aparecer sozinha.
        }
    }
}
