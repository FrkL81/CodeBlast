using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using CodeBlast.App.ViewModels;
using CodeBlast.Core.Models;
using CodeBlast.Core.Services;
using WPFMessageBox = System.Windows.MessageBox;
using WPFMessageBoxImage = System.Windows.MessageBoxImage;
using WPFMessageBoxButton = System.Windows.MessageBoxButton;
using WinFormsDialog = System.Windows.Forms.DialogResult;
using WinFormsSaveFileDialog = System.Windows.Forms.SaveFileDialog;

namespace CodeBlast.App.Views;

public partial class MainWindow : Window
{
    private MainViewModel? _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
        StateChanged += (_, _) => UpdateMaxRestoreIcon();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _viewModel = DataContext as MainViewModel;
        if (_viewModel != null)
        {
            await _viewModel.InitializeAsync(); // NUEVO
            _viewModel.CurrentOutputMode = GetOutputMode();
        }
    }

    private void OutputModeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_viewModel == null) return;
        _viewModel.CurrentOutputMode = GetOutputMode();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        else
        {
            DragMove();
        }
    }

    private void MinimizeWindow_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaxRestoreWindow_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

    private void UpdateMaxRestoreIcon()
    {
        if (MaxRestoreButton != null)
            MaxRestoreButton.Content = WindowState == WindowState.Maximized ? "❐" : "□";
    }

    private async void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Seleccionar carpeta del proyecto"
        };

        if (dialog.ShowDialog() == true)
        {
            if (_viewModel != null)
            {
                var button = sender as System.Windows.Controls.Button;
                if (button != null)
                {
                    button.IsEnabled = false;
                    button.Content = "⏳ Cargando...";
                }

                await _viewModel.OpenFolderAsync(dialog.FolderName);
                ProjectPathText.Text = dialog.FolderName;
                RefreshBtn.IsEnabled = true;

                if (button != null)
                {
                    button.IsEnabled = true;
                    button.Content = "📁 Abrir carpeta";
                }
            }
        }
    }

    private async void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel == null) return;

        var settingsWindow = new SettingsWindow(
            _viewModel.RespectGitIgnore,
            _viewModel.RespectCodeBlastIgnore,
            _viewModel.ProjectPath)
        {
            Owner = this
        };

        if (settingsWindow.ShowDialog() == true)
        {
            _viewModel.RespectGitIgnore = settingsWindow.RespectGitIgnore;
            _viewModel.RespectCodeBlastIgnore = settingsWindow.RespectCodeBlastIgnore;
            _viewModel.IncludeBinariesInOutput = settingsWindow.IncludeBinariesInOutput;
            _viewModel.TreatSvgAsBinary = settingsWindow.TreatSvgAsBinary;
            _viewModel.AutoUpdateSnapshot = settingsWindow.AutoUpdateSnapshot;

            if (settingsWindow.RequiresRescan && !string.IsNullOrEmpty(_viewModel.ProjectPath))
            {
                // Recargar el proyecto automáticamente para aplicar las nuevas exclusiones
                await _viewModel.OpenFolderAsync(_viewModel.ProjectPath);
            }
        }
    }

    private void Donation_Click(object sender, RoutedEventArgs e)
    {
        var donationWindow = new DonationWindow
        {
            Owner = this
        };
        donationWindow.ShowDialog();
    }

    private async void RefreshProject_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel == null || string.IsNullOrEmpty(_viewModel.ProjectPath)) return;

        RefreshBtn.IsEnabled = false;
        var originalContent = RefreshBtn.Content;
        RefreshBtn.Content = "⏳...";

        await _viewModel.RefreshProjectAsync();

        RefreshBtn.Content = originalContent;
        RefreshBtn.IsEnabled = true;
    }

    private void About_Click(object sender, RoutedEventArgs e)
    {
        var aboutWindow = new AboutWindow
        {
            Owner = this
        };
        aboutWindow.ShowDialog();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_viewModel != null)
        {
            _viewModel.FilterNodes(SearchBox.Text);
        }
    }

    private async void FileTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is FileNode node && _viewModel != null)
        {
            Logger.Log($"FileTree_SelectedItemChanged: {node.Name}");
            await _viewModel.SetPreviewFileAsync(node);
        }
        else
        {
            Logger.Log($"FileTree_SelectedItemChanged: node is null or viewModel is null", "DEBUG");
        }
    }

    private async void FileNameText_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is TextBlock textBlock && textBlock.DataContext is FileNode node && _viewModel != null)
        {
            Logger.Log($"FileNameText_MouseLeftButtonDown: {node.Name}");
            await _viewModel.SetPreviewFileAsync(node);
            e.Handled = true; // Evitar que el TreeView procese el click
        }
    }

    private void PreviewTab_Click(object sender, RoutedEventArgs e)
    {
        PreviewPanel.Visibility = Visibility.Visible;
        OutputPanel.Visibility = Visibility.Collapsed;
        SetTabActive(PreviewTabBtn, true);
        SetTabActive(OutputTabBtn, false);
    }

    private void OutputTab_Click(object sender, RoutedEventArgs e)
    {
        PreviewPanel.Visibility = Visibility.Collapsed;
        OutputPanel.Visibility = Visibility.Visible;
        SetTabActive(PreviewTabBtn, false);
        SetTabActive(OutputTabBtn, true);
    }

    private static void SetTabActive(System.Windows.Controls.Button btn, bool active)
    {
        // Walk the template to update border and text color
        if (btn.Template.FindName("TabBorder", btn) is Border border)
            border.BorderBrush = active
                ? new System.Windows.Media.SolidColorBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#6E6EFF"))
                : System.Windows.Media.Brushes.Transparent;

        if (btn.Template.FindName("TabText", btn) is TextBlock text)
            text.Foreground = active
                ? new System.Windows.Media.SolidColorBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#E8E8F0"))
                : new System.Windows.Media.SolidColorBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#9090A8"));
    }
    private async void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel != null)
            await _viewModel.SelectAllAsync();
    }

    private async void DeselectAll_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel != null)
            await _viewModel.DeselectAllAsync();
    }

    private async void SelectModified_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel == null) return;
        if (!await _viewModel.SelectModifiedAsync())
        {
            WPFMessageBox.Show(
                "Aún no hay una línea base de cambios. Copia o exporta contenido una primera vez, o pulsa «📌 Fijar base actual» en el menú ⋯.",
                "CodeBlast", WPFMessageBoxButton.OK, WPFMessageBoxImage.Information);
        }
    }

    private void SnapshotMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.ContextMenu != null)
        {
            btn.ContextMenu.PlacementTarget = btn;
            btn.ContextMenu.IsOpen = true;
        }
    }

    private async void ConfirmSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel != null)
            await _viewModel.CommitPendingManifestAsync();
    }

    private async void UndoSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel == null) return;
        if (await _viewModel.UndoLastSnapshotAsync())
        {
            WPFMessageBox.Show("Se restauró la línea base anterior.", "CodeBlast",
                WPFMessageBoxButton.OK, WPFMessageBoxImage.Information);
        }
    }

    private async void CaptureBaseline_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel == null) return;
        if (await _viewModel.CaptureBaselineFromCurrentDiskAsync())
        {
            WPFMessageBox.Show("Línea base fijada con el estado actual del proyecto.", "CodeBlast",
                WPFMessageBoxButton.OK, WPFMessageBoxImage.Information);
        }
    }

    private async void GenerateOutput_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel == null)
            return;

        var button = sender as System.Windows.Controls.Button;
        var originalContent = button?.Content;
        if (button != null) button.IsEnabled = false;

        try
        {
            var mode = GetOutputMode();
            // Previsualización delta sin tocar el manifiesto pendiente de Copiar/Exportar.
            await _viewModel.GenerateWithManifestAsync(mode, recordPendingManifest: false);

            // Cambiar al tab Output automáticamente
            OutputTab_Click(this, new RoutedEventArgs());

            if (button != null)
            {
                button.Content = "✓ Generado";
                await Task.Delay(1500);
            }
        }
        finally
        {
            if (button != null)
            {
                button.IsEnabled = true;
                button.Content = originalContent;
            }
        }
    }

    private async void CopyToClipboard_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel == null)
            return;

        var button = sender as System.Windows.Controls.Button;
        var originalContent = button?.Content;
        var mode = GetOutputMode();

        try
        {
            if (button != null)
            {
                button.IsEnabled = false;
                button.Content = "⏳ Generando...";
            }

            // Regenerar siempre con manifiesto/delta para no copiar un payload obsoleto.
            await _viewModel.GenerateWithManifestAsync(mode);

            try
            {
                System.Windows.Clipboard.SetText(_viewModel.OutputText);
            }
            catch (System.Runtime.InteropServices.ExternalException ex)
            {
                Logger.LogError("No se pudo escribir en el portapapeles", ex);
                WPFMessageBox.Show(
                    "No se pudo acceder al portapapeles. Cierra otras aplicaciones que puedan estar usándolo e inténtalo de nuevo.",
                    "CodeBlast", WPFMessageBoxButton.OK, WPFMessageBoxImage.Warning);
                return; // No confirmar el snapshot si falló el portapapeles
            }

            if (mode != OutputMode.FileMapOnly && _viewModel.AutoUpdateSnapshot)
                await _viewModel.CommitPendingManifestAsync();

            if (button != null)
            {
                button.Content = "✓ Copiado";
                await Task.Delay(1500);
            }
        }
        finally
        {
            if (button != null)
            {
                button.IsEnabled = true;
                button.Content = originalContent;
            }
        }
    }

    private async Task GenerateOutputInternal()
    {
        if (_viewModel == null)
            return;

        var mode = GetOutputMode();
        var payload = await _viewModel.GeneratePayloadAsync(mode);
        _viewModel.OutputText = payload;
    }

    private async void ExportFile_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel == null) return;

        var settingsService = new SettingsService();
        var settings = settingsService.LoadSettings();
        bool isMarkdown = settings.OutputFormat == "Markdown";
        
        var ext = isMarkdown ? "md" : "txt";
        var filter = isMarkdown ? "Archivos Markdown|*.md" : "Archivos de texto|*.txt";

        var saveDialog = new WinFormsSaveFileDialog
        {
            Filter = filter,
            Title = $"Exportar como {ext.ToUpper()}"
        };
        
        var projectName = string.IsNullOrEmpty(_viewModel.ProjectPath) 
            ? "output" 
            : System.IO.Path.GetFileName(_viewModel.ProjectPath);
            
        saveDialog.FileName = $"{projectName}_{DateTime.Now:yyyyMMdd_HHmmss}.{ext}";

        if (saveDialog.ShowDialog() == WinFormsDialog.OK)
        {
            var button = sender as System.Windows.Controls.Button;
            var originalContent = button?.Content;

            try
            {
                if (button != null)
                {
                    button.IsEnabled = false;
                    button.Content = "⏳ Exportando...";
                }

                // Regenerar siempre con manifiesto/delta para no exportar un payload obsoleto.
                var mode = GetOutputMode();
                await _viewModel.GenerateWithManifestAsync(mode);

                var exportService = new CodeBlast.Core.Services.ExportService();
                await exportService.ExportToFileAsync(_viewModel.OutputText, saveDialog.FileName);

                if (mode != OutputMode.FileMapOnly && _viewModel.AutoUpdateSnapshot)
                    await _viewModel.CommitPendingManifestAsync();

                WPFMessageBox.Show($"Archivo exportado correctamente como .{ext}", "CodeBlast",
                    WPFMessageBoxButton.OK, WPFMessageBoxImage.Information);
            }
            finally
            {
                if (button != null)
                {
                    button.IsEnabled = true;
                    button.Content = originalContent;
                }
            }
        }
    }

    private void ManagePrompts_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel == null) return;

        var promptWindow = new PromptManagerWindow(_viewModel.PromptRepository)
        {
            Owner = this
        };
        
        promptWindow.ShowDialog();
        
        // Refrescar la selección actual si fue eliminada
        if (_viewModel.SelectedPrompt != null && !_viewModel.Prompts.Contains(_viewModel.SelectedPrompt))
        {
            _viewModel.SelectedPrompt = null;
        }
    }

    private OutputMode GetOutputMode()
    {
        if (FileMapOnlyRadio.IsChecked == true)
            return OutputMode.FileMapOnly;
        if (ContentOnlyRadio.IsChecked == true)
            return OutputMode.ContentOnly;
        return OutputMode.Both;
    }
}
