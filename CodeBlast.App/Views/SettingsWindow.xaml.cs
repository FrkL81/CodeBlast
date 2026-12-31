using System.Windows;
using CodeBlast.Core.Services;

namespace CodeBlast.App.Views;

public partial class SettingsWindow : Window
{
    private readonly SettingsService _settingsService;
    private AppSettings _settings;
    private readonly string _projectPath;

    public bool RespectGitIgnore { get; private set; }
    public bool RespectCodeBlastIgnore { get; private set; }
    public bool IncludeBinariesInOutput { get; private set; }
    public bool TreatSvgAsBinary { get; private set; }
    public bool AutoUpdateSnapshot { get; private set; }
    public bool RequiresRescan { get; private set; }

    public SettingsWindow(bool currentRespectGitIgnore, bool currentRespectCodeBlastIgnore, string projectPath)
    {
        InitializeComponent();
        _settingsService = new SettingsService();
        _settings = _settingsService.LoadSettings();
        _projectPath = projectPath;

        // Cargar ambos valores desde la configuración persistida
        RespectGitIgnore = _settings.RespectGitIgnore;
        RespectCodeBlastIgnore = _settings.RespectCodeBlastIgnore;
        RespectGitIgnoreCheckBox.IsChecked = RespectGitIgnore;
        RespectCodeBlastIgnoreCheckBox.IsChecked = RespectCodeBlastIgnore;
        ExcludeCacheCheckBox.IsChecked = _settings.ExcludeCacheFile;

        IncludeBinariesInOutput = _settings.IncludeBinariesInOutput;
        TreatSvgAsBinary = _settings.TreatSvgAsBinary;
        IncludeBinariesCheckBox.IsChecked = IncludeBinariesInOutput;
        TreatSvgAsBinaryCheckBox.IsChecked = TreatSvgAsBinary;

        // Cargar formato actual
        FormatMdRadio.IsChecked = _settings.OutputFormat == "Markdown";
        FormatXmlRadio.IsChecked = _settings.OutputFormat != "Markdown";

        // NUEVO: Cargar posición del prompt
        PosBottomRadio.IsChecked = _settings.PromptInjectionPosition == "Bottom";
        PosTopRadio.IsChecked = _settings.PromptInjectionPosition != "Bottom";

        AutoUpdateSnapshot = _settings.AutoUpdateSnapshot;
        AutoUpdateSnapshotCheckBox.IsChecked = AutoUpdateSnapshot;

        // Deshabilitar el botón si no hay un proyecto abierto
        if (string.IsNullOrEmpty(_projectPath))
        {
            EditIgnoreBtn.IsEnabled = false;
            EditIgnoreBtn.Content = "Abre un proyecto primero";
        }
    }

    private void EditIgnore_Click(object sender, RoutedEventArgs e)
    {
        var editor = new IgnoreEditorWindow(_projectPath) { Owner = this };
        if (editor.ShowDialog() == true && editor.WasSaved)
        {
            RequiresRescan = true;
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        DragMove();
    }

    private void CloseWindow_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var newRespectGitIgnore = RespectGitIgnoreCheckBox.IsChecked == true;
        var newRespectCodeBlastIgnore = RespectCodeBlastIgnoreCheckBox.IsChecked == true;
        var newIncludeBinaries = IncludeBinariesCheckBox.IsChecked == true;
        var newTreatSvgAsBinary = TreatSvgAsBinaryCheckBox.IsChecked == true;
        if (RespectGitIgnore != newRespectGitIgnore
            || RespectCodeBlastIgnore != newRespectCodeBlastIgnore
            || IncludeBinariesInOutput != newIncludeBinaries
            || TreatSvgAsBinary != newTreatSvgAsBinary)
        {
            RequiresRescan = true;
        }
        RespectGitIgnore = newRespectGitIgnore;
        RespectCodeBlastIgnore = newRespectCodeBlastIgnore;
        IncludeBinariesInOutput = newIncludeBinaries;
        TreatSvgAsBinary = newTreatSvgAsBinary;

        _settings.RespectGitIgnore = newRespectGitIgnore;
        _settings.RespectCodeBlastIgnore = newRespectCodeBlastIgnore;
        _settings.IncludeBinariesInOutput = newIncludeBinaries;
        _settings.TreatSvgAsBinary = newTreatSvgAsBinary;
        _settings.ExcludeCacheFile = ExcludeCacheCheckBox.IsChecked == true;
        
        // Guardar nuevo formato y forzar recálculo si cambió
        var newFormat = FormatMdRadio.IsChecked == true ? "Markdown" : "XmlLike";
        if (_settings.OutputFormat != newFormat)
        {
            _settings.OutputFormat = newFormat;
            RequiresRescan = true; // Esto recargará el proyecto y recalculará los tokens exactos
        }

        // NUEVO: Guardar posición del prompt
        _settings.PromptInjectionPosition = PosBottomRadio.IsChecked == true ? "Bottom" : "Top";

        // El modo automático/manual del snapshot no exige rescan.
        AutoUpdateSnapshot = AutoUpdateSnapshotCheckBox.IsChecked == true;
        _settings.AutoUpdateSnapshot = AutoUpdateSnapshot;

        _settingsService.SaveSettings(_settings);
        
        DialogResult = true;
        Close();
    }
}
