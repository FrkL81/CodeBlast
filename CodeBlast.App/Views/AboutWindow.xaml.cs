using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using CodeBlast.Core.Services;

namespace CodeBlast.App.Views;

public partial class AboutWindow : Window
{
    private readonly UpdateCheckService _updateService = new();
    private string? _latestReleaseUrl;

    public AboutWindow()
    {
        InitializeComponent();

        // Cargar versión dinámica del ensamblado
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        if (version != null)
        {
            VersionText.Text = $"v{version.Major}.{version.Minor}.{version.Build}";
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        DragMove();
    }

    private void CloseWindow_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OpenRepo_Click(object sender, RoutedEventArgs e)
    {
        OpenSafeUrl("https://github.com/FrkL81/CodeBlast");
    }

    private static void OpenSafeUrl(string? url)
    {
        if (!UpdateCheckService.IsAllowedReleaseUrl(url) &&
            !string.Equals(url, "https://github.com/FrkL81/CodeBlast", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = url!,
                UseShellExecute = true
            };
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            Logger.LogError("Error abriendo enlace del repositorio", ex);
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesBtn.IsEnabled = false;
        CheckUpdatesBtn.Content = "⏳ Buscando...";
        OpenReleaseBtn.Visibility = Visibility.Collapsed;
        _latestReleaseUrl = null;
        UpdateStatusText.Visibility = Visibility.Visible;
        UpdateStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xC8, 0xC8, 0xD8));
        UpdateStatusText.Text = "Comprobando...";

        try
        {
            var currentVersion = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
            var result = await _updateService.CheckForUpdatesAsync(currentVersion);

            switch (result.Status)
            {
                case UpdateCheckStatus.UpToDate:
                    UpdateStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x7C, 0xE3, 0x8B));
                    UpdateStatusText.Text = "Estás usando la última versión.";
                    break;
                case UpdateCheckStatus.UpdateAvailable:
                    UpdateStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xC8, 0xC8, 0xD8));
                    UpdateStatusText.Text = $"Nueva versión disponible: {result.LatestVersion}";
                    _latestReleaseUrl = result.ReleaseUrl;
                    OpenReleaseBtn.Content = $"⬇ Ver Release {result.LatestVersion}";
                    OpenReleaseBtn.Visibility = Visibility.Visible;
                    break;
                case UpdateCheckStatus.Error:
                    UpdateStatusText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF0, 0xA0, 0xA0));
                    UpdateStatusText.Text = result.Message ?? "No se pudo comprobar la versión.";
                    break;
            }
        }
        finally
        {
            CheckUpdatesBtn.IsEnabled = true;
            CheckUpdatesBtn.Content = "🔄 Buscar actualizaciones";
        }
    }

    private void OpenRelease_Click(object sender, RoutedEventArgs e)
    {
        if (UpdateCheckService.IsAllowedReleaseUrl(_latestReleaseUrl))
        {
            OpenSafeUrl(_latestReleaseUrl);
        }
    }
}
