using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Bakko.App.Helpers;

/// <summary>Ícone do Bakko na área de notificação do Windows (ao lado do relógio).</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;

    public event EventHandler? OpenRequested;
    public event EventHandler? ExitRequested;

    public TrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();

        var open = new Forms.ToolStripMenuItem("Abrir Bakko", null, (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty));
        open.Font = new Drawing.Font(open.Font, Drawing.FontStyle.Bold);
        menu.Items.Add(open);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Sair", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty)));

        _icon = new Forms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "Bakko - Backup PostgreSQL",
            ContextMenuStrip = menu,
            Visible = true,
        };

        // Clique simples com o botão esquerdo abre a janela; o direito mostra o menu.
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
                OpenRequested?.Invoke(this, EventArgs.Empty);
        };
        _icon.BalloonTipClicked += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
    }

    public void ShowNotification(string title, string text) =>
        _icon.ShowBalloonTip(4000, title, text, Forms.ToolTipIcon.Info);

    private static Drawing.Icon LoadIcon()
    {
        var resource = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/Bakko.ico"))
            ?? throw new InvalidOperationException("Ícone Assets/Bakko.ico não encontrado nos recursos.");
        using var stream = resource.Stream;
        return new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
    }

    public void Dispose()
    {
        // Sem isso o ícone fica "fantasma" na área de notificação até passar o mouse.
        _icon.Visible = false;
        _icon.Dispose();
    }
}
