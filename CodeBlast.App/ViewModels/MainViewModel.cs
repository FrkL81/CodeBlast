using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CodeBlast.Core.Collections;
using CodeBlast.Core.Models;
using CodeBlast.Core.Services;
using System.Threading;
using CoreCheckState = CodeBlast.Core.Models.CheckState;

namespace CodeBlast.App.ViewModels;

public class MainViewModel : INotifyPropertyChanged
{
    private readonly SettingsService _settingsService;
    private readonly GitIgnoreParser _gitIgnoreParser;
    private readonly GitIgnoreParser _codeBlastIgnoreParser;
    private readonly CustomRulesService _customRulesService;
    private readonly ExclusionEngine _exclusionEngine;
    private readonly PromptRepository _promptRepository;
    public PromptRepository PromptRepository => _promptRepository;
    private PromptTemplate? _selectedPrompt;
    private ObservableCollection<PromptTemplate> _prompts = new();

    private bool _respectGitIgnore = true;
    private bool _respectCodeBlastIgnore = true;
    private bool _includeBinariesInOutput;
    private bool _treatSvgAsBinary;
    private bool _isLoading;
    private string _projectPath = string.Empty;
    private int _selectedFileCount;
    private int _rawTokenCount;
    private int _outputTokenCount;
    private OutputMode _currentOutputMode = OutputMode.Both;
    private string _previewText = "Seleccione un archivo para previsualizar";
    private string _outputText = "El output generado aparecerá aquí";
    private string _previewFileName = string.Empty;
    private string _previewMeta = string.Empty;
    private System.Windows.Visibility _previewHeaderVisibility = System.Windows.Visibility.Collapsed;
    private double _splitterPosition = 0.35;
    
    private BulkObservableCollection<FileNode> _rootNodes = new();
    private readonly HashSet<FileNode> _selectedNodes = new();
    private readonly object _selectedNodesLock = new(); 
    private readonly TokenCache _tokenCache = new();
    private CancellationTokenSource _tokenCts = new();
    private readonly ProjectSnapshotService _snapshotService = new();
    private ProjectSnapshot? _currentSnapshot;
    private SnapshotDiffResult? _lastDiff;
    private PendingSnapshotManifest? _pendingManifest;
    private bool _autoUpdateSnapshot = true;
    private string _deltaSummaryText = "Sin línea base aún: copia o exporta contenido para fijar el punto cero.";

    public bool HasOpenProject => !string.IsNullOrEmpty(ProjectPath);
    public bool HasBaseline => _currentSnapshot != null;
    public bool HasPendingManifest => _pendingManifest != null;
    public bool CanUndoSnapshot => HasBaseline && _snapshotService.CanUndo();
    public string DeltaSummaryText => _deltaSummaryText;

    public bool AutoUpdateSnapshot
    {
        get => _autoUpdateSnapshot;
        set { _autoUpdateSnapshot = value; OnPropertyChanged(nameof(AutoUpdateSnapshot)); }
    }

    private void NotifySnapshotStateChanged()
    {
        OnPropertyChanged(nameof(HasOpenProject));
        OnPropertyChanged(nameof(HasBaseline));
        OnPropertyChanged(nameof(HasPendingManifest));
        OnPropertyChanged(nameof(CanUndoSnapshot));
        OnPropertyChanged(nameof(DeltaSummaryText));
        OnPropertyChanged(nameof(AutoUpdateSnapshot));
    }

    public BulkObservableCollection<FileNode> RootNodes
    {
        get => _rootNodes;
        set { _rootNodes = value; OnPropertyChanged(nameof(RootNodes)); }
    }

    public string ProjectPath
    {
        get => _projectPath;
        set { _projectPath = value; OnPropertyChanged(nameof(ProjectPath)); OnPropertyChanged(nameof(HasOpenProject)); }
    }

    public int SelectedFileCount
    {
        get => _selectedFileCount;
        set { _selectedFileCount = value; OnPropertyChanged(nameof(SelectedFileCount)); }
    }

    public int RawTokenCount
    {
        get => _rawTokenCount;
        set { _rawTokenCount = value; OnPropertyChanged(nameof(RawTokenCount)); }
    }

    public int OutputTokenCount
    {
        get => _outputTokenCount;
        set { _outputTokenCount = value; OnPropertyChanged(nameof(OutputTokenCount)); }
    }

    public OutputMode CurrentOutputMode
    {
        get => _currentOutputMode;
        set
        {
            if (_currentOutputMode == value) return;
            _currentOutputMode = value;
            OnPropertyChanged(nameof(CurrentOutputMode));
            ScheduleTokenRecalculation();
        }
    }

    public string PreviewText
    {
        get => _previewText;
        set { _previewText = value; OnPropertyChanged(nameof(PreviewText)); }
    }

    public string OutputText
    {
        get => _outputText;
        set { _outputText = value; OnPropertyChanged(nameof(OutputText)); }
    }

    public string PreviewFileName
    {
        get => _previewFileName;
        set { _previewFileName = value; OnPropertyChanged(nameof(PreviewFileName)); }
    }

    public string PreviewMeta
    {
        get => _previewMeta;
        set { _previewMeta = value; OnPropertyChanged(nameof(PreviewMeta)); }
    }

    public System.Windows.Visibility PreviewHeaderVisibility
    {
        get => _previewHeaderVisibility;
        set { _previewHeaderVisibility = value; OnPropertyChanged(nameof(PreviewHeaderVisibility)); }
    }

    public double SplitterPosition
    {
        get => _splitterPosition;
        set { _splitterPosition = value; OnPropertyChanged(nameof(SplitterPosition)); }
    }

    public bool IsLoading
    {
        get => _isLoading;
        set { _isLoading = value; OnPropertyChanged(nameof(IsLoading)); }
    }

    public ObservableCollection<PromptTemplate> Prompts
    {
        get => _prompts;
        set { _prompts = value; OnPropertyChanged(nameof(Prompts)); }
    }

    public PromptTemplate? SelectedPrompt
    {
        get => _selectedPrompt;
        set 
        { 
            _selectedPrompt = value; 
            OnPropertyChanged(nameof(SelectedPrompt)); 
            
            // Persistir también cuando se limpia la selección (value == null)
            var settings = _settingsService.LoadSettings();
            settings.SelectedPromptId = value?.Id ?? string.Empty;
            _settingsService.SaveSettings(settings);

            ScheduleTokenRecalculation();
        }
    }

    private const int PreviewMaxChars = 20_000;
    private const int PreviewMaxLines = 300;

    public MainViewModel()
    {
        _settingsService = new SettingsService();
        _gitIgnoreParser = new GitIgnoreParser();
        _codeBlastIgnoreParser = new GitIgnoreParser();
        _customRulesService = new CustomRulesService();
        _exclusionEngine = new ExclusionEngine(_gitIgnoreParser, _codeBlastIgnoreParser, _customRulesService);

        var settings = _settingsService.LoadSettings();
        _respectGitIgnore = settings.RespectGitIgnore;
        _respectCodeBlastIgnore = settings.RespectCodeBlastIgnore;
        _includeBinariesInOutput = settings.IncludeBinariesInOutput;
        _treatSvgAsBinary = settings.TreatSvgAsBinary;
        _autoUpdateSnapshot = settings.AutoUpdateSnapshot;
        _exclusionEngine.SetRespectGitIgnore(_respectGitIgnore);
        _exclusionEngine.SetRespectCodeBlastIgnore(_respectCodeBlastIgnore);

        _promptRepository = new PromptRepository();
    }

    public bool RespectGitIgnore
    {
        get => _respectGitIgnore;
        set
        {
            _respectGitIgnore = value;
            _exclusionEngine.SetRespectGitIgnore(value);
            OnPropertyChanged(nameof(RespectGitIgnore));
        }
    }

    public bool RespectCodeBlastIgnore
    {
        get => _respectCodeBlastIgnore;
        set
        {
            _respectCodeBlastIgnore = value;
            _exclusionEngine.SetRespectCodeBlastIgnore(value);
            OnPropertyChanged(nameof(RespectCodeBlastIgnore));
        }
    }

    public bool IncludeBinariesInOutput
    {
        get => _includeBinariesInOutput;
        set
        {
            if (_includeBinariesInOutput == value) return;
            _includeBinariesInOutput = value;
            OnPropertyChanged(nameof(IncludeBinariesInOutput));
        }
    }

    public bool TreatSvgAsBinary
    {
        get => _treatSvgAsBinary;
        set
        {
            if (_treatSvgAsBinary == value) return;
            _treatSvgAsBinary = value;
            OnPropertyChanged(nameof(TreatSvgAsBinary));
        }
    }

    public async Task OpenFolderAsync(string folderPath)
    {
        if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
            return;

        try
        {
            Logger.Log($"Opening folder: {folderPath}");
            if (!string.Equals(ProjectPath, folderPath, StringComparison.OrdinalIgnoreCase))
            {
                _pendingManifest = null;
                _currentSnapshot = null;
                _lastDiff = null;
                NotifySnapshotStateChanged();
            }
            IsLoading = true;
            // NUEVO: Limpiar paneles
            OutputText = "El output generado aparecerá aquí";
            PreviewText = "Seleccione un archivo para previsualizar";
            PreviewFileName = string.Empty;
            PreviewMeta = string.Empty;
            PreviewHeaderVisibility = System.Windows.Visibility.Collapsed;

            // Forzar actualización del UI antes de empezar el trabajo pesado
            await Task.Delay(50);

            ProjectPath = folderPath;
            foreach (var node in RootNodes)
            {
                UnsubscribeFromAllNodes(node);
            }
            RootNodes.Clear();
            lock (_selectedNodesLock) { _selectedNodes.Clear(); } 
            _tokenCache.Initialize(folderPath);
            await _tokenCache.LoadAsync();
            Logger.Log("Token cache loaded.");

            await _gitIgnoreParser.LoadFromDirectoryAsync(folderPath, ".gitignore");
            await _codeBlastIgnoreParser.LoadFromDirectoryAsync(folderPath, ".codeblastignore");
            Logger.Log("Gitignore and CodeBlastIgnore rules loaded.");

            LoadExclusionRules(folderPath);

            var scanner = new FileSystemScanner(
                folderPath,
                _exclusionEngine,
                treatSvgAsBinary: _treatSvgAsBinary,
                allowBinarySelection: _includeBinariesInOutput);
            var nodes = await scanner.ScanAsync();
            Logger.Log($"Scan complete. Found {nodes.Count} branch structures.");

            foreach (var node in nodes)
            {
                SubscribeToAllNodes(node); 
            }

            RootNodes.AddRange(nodes);
            Logger.Log("Nodes added to RootNodes.");

            // Seleccionar todos los archivos automáticamente (en background)
            // Seleccionar todos los archivos automáticamente (en background)
            await Task.Run(() => SetAllNodesCheckState(RootNodes, CoreCheckState.Checked));
            Logger.Log($"All nodes check state set to Checked. Selected index size: {_selectedNodes.Count}");

            // Cargar línea base y calcular diff para etiquetar ChangeStatus
            await LoadSnapshotAndApplyDiffAsync(FlattenNodes(RootNodes).ToList());

            // Calcular tokens
            ScheduleTokenRecalculation();
            Logger.Log("Token recalculation scheduled.");

            // Verificar binarios desconocidos en background
            _ = Task.Run(() => VerifyUnknownBinaryFilesAsync(nodes));
            Logger.Log("Background binary verification started.");

            // Mostrar el primer archivo en el preview
            var firstFile = FindFirstFile(RootNodes);
            if (firstFile != null)
                await SetPreviewFileAsync(firstFile);

            IsLoading = false;
            Logger.Log("Folder opened successfully.");
        }
        catch (Exception ex)
        {
            Logger.LogError("Error in OpenFolderAsync", ex);
            IsLoading = false;
            System.Windows.MessageBox.Show($"Ocurrió un error al abrir la carpeta: {ex.Message}", "Error fatal", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
    }

    public async Task InitializeAsync()
    {
        await _promptRepository.LoadAsync();
        Prompts = _promptRepository.GetPrompts();

            var settings = _settingsService.LoadSettings();
        var restoredPrompt = Prompts.FirstOrDefault(p => p.Id == settings.SelectedPromptId);
        var restoredId = restoredPrompt?.Id ?? string.Empty;
        if (string.Equals(settings.SelectedPromptId, restoredId, StringComparison.Ordinal))
        {
            // El Id coincide con el ajuste guardado: no reescribir settings.json
            _selectedPrompt = restoredPrompt;
            OnPropertyChanged(nameof(SelectedPrompt));
        }
        else
        {
            SelectedPrompt = restoredPrompt;
        }
    }

    private string ProcessPromptTemplate(string content, int? fileCount = null, int? tokenCount = null)
    {
        if (string.IsNullOrWhiteSpace(content)) return string.Empty;

        var projName = string.IsNullOrEmpty(ProjectPath) ? "Proyecto Desconocido" : Path.GetFileName(ProjectPath);
        var files = fileCount ?? SelectedFileCount;
        var tokens = tokenCount ?? RawTokenCount;
        
        return content
            .Replace("{{ProjectName}}", projName)
            .Replace("{{FileCount}}", files.ToString("N0"))
            .Replace("{{TokenCount}}", tokens.ToString("N0"))
            .Replace("{{Date}}", DateTime.Now.ToString("yyyy-MM-dd"));
    }

    private void LoadExclusionRules(string folderPath)
    {
        var settings = _settingsService.LoadSettings();
        var currentRules = settings.GlobalExclusions.ToList();

        if (settings.ExcludeCacheFile)
        {
            currentRules.Add(".codeblast-cache.json");
        }

        // Compatibilidad temporal con custom_rules.json hasta el Lote 2
        var customRulesPath = _settingsService.GetCustomRulesPath(folderPath);
        if (File.Exists(customRulesPath))
        {
            currentRules.AddRange(File.ReadAllLines(customRulesPath).Where(r => !string.IsNullOrWhiteSpace(r)));
        }

        _customRulesService.SetRules(currentRules.Distinct());
        Logger.Log("Global and Custom rules loaded.");
    }

    private void SubscribeToAllNodes(FileNode node)
    {
        node.PropertyChanged += OnNodePropertyChanged;
        if (node.IsDirectory)
        {
            foreach (var child in node.Children)
            {
                SubscribeToAllNodes(child);
            }
        }
    }

    private void UnsubscribeFromAllNodes(FileNode node)
    {
        node.PropertyChanged -= OnNodePropertyChanged;
        if (node.IsDirectory)
        {
            foreach (var child in node.Children)
            {
                UnsubscribeFromAllNodes(child);
            }
        }
    }

    private void OnNodePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is FileNode node && e.PropertyName == nameof(FileNode.CheckState))
        {
            // Administramos el HashSet inmediatamente solo con el nodo afectado
            if (!node.IsDirectory)
            {
                lock (_selectedNodesLock)
                {
                    if (node.CheckState == CoreCheckState.Checked && !node.IsExcluded
                        && (!node.IsBinary || _includeBinariesInOutput))
                        _selectedNodes.Add(node);
                    else
                        _selectedNodes.Remove(node);
                }
            }
            
            ScheduleTokenRecalculation();
        }
    }

    private async Task VerifyUnknownBinaryFilesAsync(IEnumerable<FileNode> nodes)
    {
        try
        {
            Logger.Log("Starting unknown binary verification.");
            await VerifyNodesRecursiveAsync(nodes);
            Logger.Log("Finished unknown binary verification.");
        }
        catch (Exception ex)
        {
            Logger.LogError("Error in VerifyUnknownBinaryFilesAsync", ex);
        }
    }

    private async Task VerifyNodesRecursiveAsync(IEnumerable<FileNode> nodes)
    {
        bool changed = false;
        foreach (var node in nodes)
        {
            if (node.IsDirectory)
            {
                await VerifyNodesRecursiveAsync(node.Children);
                continue;
            }

            if (node.NeedsBinaryVerification)
            {
                var isBinary = BinaryDetector.IsBinary(node.FullPath, 8192, _treatSvgAsBinary);
                if (isBinary)
                {
                    node.IsBinary = true;
                    // Si no se incluyen binarios, quitarlo de la selección; si se incluyen,
                    // mantenerlo seleccionado (0 tokens de contenido crudo).
                    if (!_includeBinariesInOutput)
                    {
                        lock (_selectedNodesLock)
                        {
                            if (_selectedNodes.Contains(node))
                            {
                                _selectedNodes.Remove(node);
                                changed = true;
                            }
                        }
                    }
                    else if (node.CheckState == CoreCheckState.Checked)
                    {
                        lock (_selectedNodesLock)
                        {
                            if (!_selectedNodes.Contains(node))
                            {
                                _selectedNodes.Add(node);
                                changed = true;
                            }
                        }
                    }
                }
                node.NeedsBinaryVerification = false;
            }
        }

        if (changed)
        {
            ScheduleTokenRecalculation();
        }
    }

    private void ScheduleTokenRecalculation()
    {
        _tokenCts.Cancel();
        _tokenCts = new CancellationTokenSource();
        var token = _tokenCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(200, token);
                if (!token.IsCancellationRequested)
                    await CalculateTokensAsync(token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Logger.LogError("Error in ScheduleTokenRecalculation", ex);
            }
        });
    }

    private FileNode? FindFirstFile(ObservableCollection<FileNode> nodes)
    {
        foreach (var node in nodes)
        {
            if (!node.IsDirectory && !node.IsExcluded && !node.IsBinary)
                return node;
            if (node.IsDirectory)
            {
                var found = FindFirstFile(node.Children);
                if (found != null)
                    return found;
            }
        }
        return null;
    }


    public async Task SelectAllAsync()
    {
        IsLoading = true;
        await Task.Run(() => SetAllNodesCheckState(RootNodes, CoreCheckState.Checked));
        Logger.Log($"SelectAllAsync complete. Selected: {_selectedNodes.Count} files.");
        ScheduleTokenRecalculation();
        IsLoading = false;
    }

    public async Task DeselectAllAsync()
    {
        IsLoading = true;
        await Task.Run(() => SetAllNodesCheckState(RootNodes, CoreCheckState.Unchecked));
        Logger.Log($"DeselectAllAsync complete. Selected: {_selectedNodes.Count} files.");
        ScheduleTokenRecalculation();
        IsLoading = false;
    }

    public void SelectAll()
    {
        SetAllNodesCheckState(RootNodes, CoreCheckState.Checked);
        ScheduleTokenRecalculation();
    }

    public void DeselectAll()
    {
        SetAllNodesCheckState(RootNodes, CoreCheckState.Unchecked);
        ScheduleTokenRecalculation();
    }

    private CancellationTokenSource? _searchCts;

    public async void FilterNodes(string searchText)
    {
        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;

        try
        {
            // Debounce de 250ms para no saturar la UI si el usuario teclea rápido
            await Task.Delay(250, token);

            if (string.IsNullOrWhiteSpace(searchText))
            {
                ResetVisibility(RootNodes);
                return;
            }

            var query = searchText.Trim().ToLowerInvariant();
            foreach (var node in RootNodes)
            {
                FilterNodesRecursive(node, query);
            }
        }
        catch (TaskCanceledException) { /* Ignorar si se canceló por una nueva tecla */ }
        catch (OperationCanceledException) { }
    }

    private bool FilterNodesRecursive(FileNode node, string query)
    {
        if (!node.IsDirectory)
        {
            node.IsVisible = node.Name.ToLowerInvariant().Contains(query);
            return node.IsVisible;
        }

        bool anyChildVisible = false;
        foreach (var child in node.Children)
        {
            var childVisible = FilterNodesRecursive(child, query);
            if (childVisible) anyChildVisible = true;
        }

        // Una carpeta es visible si su propio nombre coincide O si algún hijo coincide
        bool nameMatches = node.Name.ToLowerInvariant().Contains(query);
        node.IsVisible = nameMatches || anyChildVisible;
        
        // Auto-expandir la carpeta para facilitar la vista, pero solo si la coincidencia está adentro
        node.IsExpanded = anyChildVisible;

        return node.IsVisible;
    }

    private void ResetVisibility(IEnumerable<FileNode> nodes)
    {
        foreach (var node in nodes)
        {
            node.IsVisible = true;
            if (node.IsDirectory)
            {
                node.IsExpanded = false; // Contraer todo al limpiar la búsqueda
                ResetVisibility(node.Children);
            }
        }
    }

    public string GeneratePayload(OutputMode mode)
    {
        return GeneratePayloadAsync(mode).GetAwaiter().GetResult();
    }

    public string GenerateMarkdown()
    {
        return GenerateMarkdownAsync().GetAwaiter().GetResult();
    }

    public async Task<string> GeneratePayloadAsync(OutputMode mode)
    {
        List<FileNode> selectedNodes;
        lock (_selectedNodesLock) 
        { 
            selectedNodes = _selectedNodes.ToList(); 
        }
        var projectName = string.IsNullOrEmpty(ProjectPath) ? "Unknown" : Path.GetFileName(ProjectPath);
        var settings = _settingsService.LoadSettings();
        var builder = new PayloadBuilder(mode, projectName, settings.IncludeBinariesInOutput);
        
        // 1. Obtener el Payload crudo
        string payload;
        if (settings.OutputFormat.Equals("Markdown", StringComparison.OrdinalIgnoreCase))
        {
            payload = await builder.BuildMarkdownAsync(selectedNodes);
        }
        else
        {
            payload = await builder.BuildAsync(selectedNodes);
        }

        // 2. Si no hay prompt seleccionado, devolver el payload limpio
        if (SelectedPrompt == null || string.IsNullOrWhiteSpace(SelectedPrompt.Content))
        {
            return payload;
        }

        // 3. Procesar e inyectar el prompt con la cuenta real actual de selectedNodes
        // (sin depender de RawTokenCount, que puede estar desfasado si aún no terminó el debounce).
        var currentRawTokens = await CalculateCurrentRawTokenCountAsync(selectedNodes);
        var processedPrompt = ProcessPromptTemplate(SelectedPrompt.Content, selectedNodes.Count, currentRawTokens);
        
        if (settings.PromptInjectionPosition == "Bottom")
        {
            return $"{payload}\n\n{processedPrompt}";
        }
        else // Default a "Top"
        {
            return $"{processedPrompt}\n\n{payload}";
        }
    }

    /// <summary>Calcula en el momento la suma de tokens de contenido de los nodos seleccionados.</summary>
    private async Task<int> CalculateCurrentRawTokenCountAsync(List<FileNode> selectedNodes)
    {
        int totalRawTokens = 0;
        await Parallel.ForEachAsync(
            selectedNodes,
            new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount * 2 },
            async (node, ct) =>
            {
                if (node.IsBinary) return; // Los binarios nunca aportan tokens de contenido crudo

                var cached = _tokenCache.TryGet(node.FullPath);
                if (cached.HasValue)
                {
                    Interlocked.Add(ref totalRawTokens, cached.Value);
                    return;
                }

                try
                {
                    var content = await FileContentReader.ReadTextAsync(node.FullPath, ct);
                    var count = TokenCounter.CountTokens(content);
                    node.TokenCount = count;
                    _tokenCache.Set(node.FullPath, count);
                    Interlocked.Add(ref totalRawTokens, count);
                }
                catch
                {
                    Interlocked.Add(ref totalRawTokens, node.TokenCount ?? 0);
                }
            });
        return totalRawTokens;
    }

    public async Task<string> GenerateMarkdownAsync()
    {
        List<FileNode> selectedNodes;
        lock (_selectedNodesLock) 
        { 
            selectedNodes = _selectedNodes.ToList(); 
        }
        var projectName = string.IsNullOrEmpty(ProjectPath) ? "Unknown" : Path.GetFileName(ProjectPath);
        var builder = new PayloadBuilder(OutputMode.Both, projectName);
        return await builder.BuildMarkdownAsync(selectedNodes);
    }

    private static IEnumerable<FileNode> FlattenNodes(IEnumerable<FileNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            if (node.IsDirectory)
                foreach (var child in FlattenNodes(node.Children))
                    yield return child;
        }
    }

    private void UpdateDeltaSummaryText()
    {
        if (_lastDiff == null || !_lastDiff.HasBaseline)
        {
            _deltaSummaryText = "Sin línea base aún: copia o exporta contenido para fijar el punto cero.";
            return;
        }
        _deltaSummaryText = $"Cambios desde {_lastDiff.BaselineCapturedAtUtc:yyyy-MM-dd HH:mm} UTC: "
            + $"{_lastDiff.ModifiedPaths.Count} modificados, {_lastDiff.AddedPaths.Count} nuevos, "
            + $"{_lastDiff.Renamed.Count} renombrados, {_lastDiff.DeletedPaths.Count} eliminados";
    }

    private static void ApplyChangeStatuses(IEnumerable<FileNode> allNodes, SnapshotDiffResult diff)
    {
        var added = new HashSet<string>(diff.AddedPaths, StringComparer.OrdinalIgnoreCase);
        var modified = new HashSet<string>(diff.ModifiedPaths, StringComparer.OrdinalIgnoreCase);
        var unchanged = new HashSet<string>(diff.UnchangedPaths, StringComparer.OrdinalIgnoreCase);
        var knownUnsent = new HashSet<string>(diff.KnownUnsentPaths, StringComparer.OrdinalIgnoreCase);

        foreach (var node in allNodes)
        {
            if (node.IsDirectory || node.IsExcluded) continue;
            var rel = ProjectSnapshotService.NormalizeRelativePath(node.RelativePath);
            if (!diff.HasBaseline) node.ChangeStatus = FileChangeStatus.None;
            else if (added.Contains(rel)) node.ChangeStatus = FileChangeStatus.Added;
            else if (modified.Contains(rel)) node.ChangeStatus = FileChangeStatus.Modified;
            else if (unchanged.Contains(rel)) node.ChangeStatus = FileChangeStatus.Unchanged;
            else if (knownUnsent.Contains(rel)) node.ChangeStatus = FileChangeStatus.KnownUnsent;
            else node.ChangeStatus = FileChangeStatus.None;
        }
    }

    private async Task LoadSnapshotAndApplyDiffAsync(IReadOnlyList<FileNode> allNodes)
    {
        if (string.IsNullOrEmpty(ProjectPath)) return;
        _snapshotService.SetProject(ProjectPath);
        _currentSnapshot = await _snapshotService.LoadAsync();
        _lastDiff = await _snapshotService.CompareAsync(ProjectPath, allNodes, _currentSnapshot);
        ApplyChangeStatuses(allNodes, _lastDiff);
        UpdateDeltaSummaryText();
        NotifySnapshotStateChanged();
    }

    private async Task RecomputeDiffAsync()
    {
        if (string.IsNullOrEmpty(ProjectPath)) return;
        var allNodes = FlattenNodes(RootNodes).ToList();
        _lastDiff = await _snapshotService.CompareAsync(ProjectPath, allNodes, _currentSnapshot);
        ApplyChangeStatuses(allNodes, _lastDiff);
        UpdateDeltaSummaryText();
        NotifySnapshotStateChanged();
    }

    /// <summary>Desmarca todo y selecciona únicamente archivos nuevos o modificados (no destinos de renombrado).</summary>
    public async Task<bool> SelectModifiedAsync()
    {
        if (!HasBaseline) return false;

        IsLoading = true;
        try
        {
            // Re-escanear el proyecto sin resetear la selección a todo
            await RefreshProjectAsync();

            var added = new HashSet<string>(_lastDiff?.AddedPaths ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            var modified = new HashSet<string>(_lastDiff?.ModifiedPaths ?? new List<string>(), StringComparer.OrdinalIgnoreCase);

            await Task.Run(() => SetAllNodesCheckState(RootNodes, CoreCheckState.Unchecked));
            await Task.Run(() =>
            {
                foreach (var node in FlattenNodes(RootNodes))
                {
                    if (node.IsDirectory || node.IsExcluded) continue;
                    var rel = ProjectSnapshotService.NormalizeRelativePath(node.RelativePath);
                    if ((added.Contains(rel) || modified.Contains(rel))
                        && (!node.IsBinary || node.AllowBinarySelection))
                    {
                        node.CheckState = CoreCheckState.Checked;
                    }
                }
            });

            await CalculateTokensAsync();
            return true;
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Genera el payload (con delta si hay línea base) y, opcionalmente, prepara el manifiesto pendiente de confirmación.</summary>
    public async Task<PayloadBuildResult> GenerateWithManifestAsync(OutputMode mode, bool recordPendingManifest = true)
    {
        List<FileNode> selectedNodes;
        lock (_selectedNodesLock) { selectedNodes = _selectedNodes.ToList(); }

        var projectName = string.IsNullOrEmpty(ProjectPath) ? "Unknown" : Path.GetFileName(ProjectPath);
        var settings = _settingsService.LoadSettings();
        var builder = new PayloadBuilder(mode, projectName, settings.IncludeBinariesInOutput);
        bool isMarkdown = settings.OutputFormat.Equals("Markdown", StringComparison.OrdinalIgnoreCase);

        DeltaContext? delta = null;
        if (HasBaseline && _lastDiff != null && _lastDiff.HasBaseline)
        {
            bool hasChanges = _lastDiff.AddedPaths.Count > 0
                || _lastDiff.ModifiedPaths.Count > 0
                || _lastDiff.DeletedPaths.Count > 0
                || _lastDiff.Renamed.Count > 0;
            if (hasChanges)
            {
                delta = new DeltaContext(
                    _lastDiff.BaselineCapturedAtUtc ?? DateTime.UtcNow,
                    new HashSet<string>(_lastDiff.AddedPaths, StringComparer.OrdinalIgnoreCase),
                    new HashSet<string>(_lastDiff.ModifiedPaths, StringComparer.OrdinalIgnoreCase),
                    _lastDiff.DeletedPaths,
                    _lastDiff.Renamed,
                    FlattenNodes(RootNodes).ToList());
            }
        }

        var result = await builder.BuildWithManifestAsync(selectedNodes, isMarkdown, delta);

        var payload = result.Payload;
        if (SelectedPrompt != null && !string.IsNullOrWhiteSpace(SelectedPrompt.Content))
        {
            var currentRawTokens = await CalculateCurrentRawTokenCountAsync(selectedNodes);
            var processedPrompt = ProcessPromptTemplate(SelectedPrompt.Content, selectedNodes.Count, currentRawTokens);
            payload = settings.PromptInjectionPosition == "Bottom"
                ? $"{payload}\n\n{processedPrompt}"
                : $"{processedPrompt}\n\n{payload}";
        }
        OutputText = payload;

        if (recordPendingManifest)
        {
            if (mode != OutputMode.FileMapOnly)
            {
                var sentPaths = new HashSet<string>(
                    result.SentEntries.Select(e => e.RelativePath), StringComparer.OrdinalIgnoreCase);
                var unselectedNew = new List<SnapshotFileEntry>();
                foreach (var node in FlattenNodes(RootNodes))
                {
                    if (node.IsDirectory || node.IsExcluded) continue;
                    var rel = ProjectSnapshotService.NormalizeRelativePath(node.RelativePath);
                    if (sentPaths.Contains(rel)) continue;
                    // Nunca degradar un archivo previamente enviado a WasSent=false.
                    if (_currentSnapshot != null
                        && _currentSnapshot.Entries.TryGetValue(rel, out var existing)
                        && existing.WasSent)
                        continue;

                    var fi = new FileInfo(node.FullPath);
                    string hash;
                    if (_currentSnapshot != null
                        && _currentSnapshot.Entries.TryGetValue(rel, out var prev)
                        && fi.Exists
                        && prev.SizeBytes == fi.Length
                        && Math.Abs((prev.LastWriteUtc - fi.LastWriteTimeUtc).TotalSeconds) < 1)
                    {
                        hash = prev.ContentHash;
                    }
                    else
                    {
                        try { hash = await ProjectSnapshotService.ComputeContentHashAsync(node.FullPath, node.IsBinary); }
                        catch { continue; }
                    }
                    unselectedNew.Add(new SnapshotFileEntry(rel,
                        fi.Exists ? fi.Length : node.SizeBytes,
                        fi.Exists ? fi.LastWriteTimeUtc : DateTime.UtcNow,
                        hash, node.IsBinary, false));
                }

                _pendingManifest = new PendingSnapshotManifest(
                    result.SentEntries, unselectedNew, result.ReportedDeletes, result.ReportedRenames);
            }
            else
            {
                _pendingManifest = null;
            }

            NotifySnapshotStateChanged();
        }

        return result;
    }

    /// <summary>Confirma exactamente lo copiado/exportado (en modo manual, no el estado actual del disco).</summary>
    public async Task<bool> CommitPendingManifestAsync()
    {
        var manifest = _pendingManifest;
        if (manifest == null || string.IsNullOrEmpty(ProjectPath)) return false;

        _snapshotService.SetProject(ProjectPath);
        var merged = _snapshotService.BuildMergedSnapshot(_currentSnapshot, manifest, ProjectPath);
        await _snapshotService.SaveAsync(merged);
        _currentSnapshot = merged;
        _pendingManifest = null;
        await RecomputeDiffAsync();
        return true;
    }

    public async Task<bool> UndoLastSnapshotAsync()
    {
        if (!CanUndoSnapshot) return false;
        if (!_snapshotService.UndoLastCommit()) return false;
        _snapshotService.SetProject(ProjectPath);
        _currentSnapshot = await _snapshotService.LoadAsync();
        _pendingManifest = null;
        await RecomputeDiffAsync();
        return true;
    }

    /// <summary>Fija explícitamente como punto cero todos los archivos escaneados actuales (WasSent = true).</summary>
    public async Task<bool> CaptureBaselineFromCurrentDiskAsync()
    {
        if (string.IsNullOrEmpty(ProjectPath)) return false;
        _snapshotService.SetProject(ProjectPath);

        var allNodes = FlattenNodes(RootNodes).Where(n => !n.IsDirectory && !n.IsExcluded).ToList();
        var sent = new List<SentFileManifestEntry>();
        foreach (var node in allNodes)
        {
            string hash;
            try { hash = await ProjectSnapshotService.ComputeContentHashAsync(node.FullPath, node.IsBinary); }
            catch { continue; }
            var fi = new FileInfo(node.FullPath);
            sent.Add(new SentFileManifestEntry(
                ProjectSnapshotService.NormalizeRelativePath(node.RelativePath),
                fi.Exists ? fi.Length : node.SizeBytes,
                fi.Exists ? fi.LastWriteTimeUtc : DateTime.UtcNow,
                hash,
                node.IsBinary));
        }

        var manifest = new PendingSnapshotManifest(sent,
            Array.Empty<SnapshotFileEntry>(),
            Array.Empty<string>(),
            Array.Empty<RenamedFileInfo>());
        var snapshot = _snapshotService.BuildMergedSnapshot(null, manifest, ProjectPath);
        await _snapshotService.SaveAsync(snapshot);
        _currentSnapshot = snapshot;
        _pendingManifest = null;
        await RecomputeDiffAsync();
        return true;
    }

    public async Task SetPreviewFileAsync(FileNode node)
    {
        if (node == null)
        {
            Logger.Log("SetPreviewFileAsync: node is null", "WARN");
            return;
        }

        Logger.Log($"SetPreviewFileAsync called: {node.Name}, IsDirectory: {node.IsDirectory}");

        if (node.IsDirectory || !File.Exists(node.FullPath))
        {
            Logger.Log($"SetPreviewFileAsync: Skipping - IsDirectory={node.IsDirectory}, Exists={File.Exists(node.FullPath)}", "DEBUG");
            return;
        }

        PreviewFileName = node.Name;

        if (node.IsBinary)
        {
            // No leer contenido crudo de binarios: mostrar metadatos legibles
            var metadata = BinaryMetadataReader.Read(node.FullPath);
            var lines = new List<string> { metadata.ToSummaryText() };
            var dimensions = metadata.FormatDimensions();
            if (!string.IsNullOrEmpty(dimensions)) lines.Add($"Dimensiones: {dimensions}");
            if (!string.IsNullOrWhiteSpace(metadata.FileVersion)) lines.Add($"Versión: {metadata.FileVersion}");
            lines.Add("Archivo binario: el contenido crudo no se muestra ni se envía al modelo.");
            PreviewText = string.Join(Environment.NewLine, lines);
            PreviewMeta = $"{node.RelativePath}  ·  {metadata.FormatSize()}  ·  0 tokens";
            PreviewHeaderVisibility = System.Windows.Visibility.Visible;
            Logger.Log($"SetPreviewFileAsync: binary metadata preview for {node.Name}", "DEBUG");
            return;
        }

        var sizeKb = node.SizeBytes > 0 ? node.SizeBytes / 1024.0 : new FileInfo(node.FullPath).Length / 1024.0;
        var tokens = node.TokenCount.HasValue ? $"~{node.TokenCount:N0} tokens" : "tokens: —";
        PreviewMeta = $"{node.RelativePath}  ·  {sizeKb:F1} KB  ·  {tokens}";
        PreviewHeaderVisibility = System.Windows.Visibility.Visible;

        try
        {
            var content = await FileContentReader.ReadTextAsync(node.FullPath);
            var lines = content.Split('\n');
            bool truncated = false;

            if (lines.Length > PreviewMaxLines)
            {
                content = string.Join('\n', lines.Take(PreviewMaxLines));
                truncated = true;
            }
            else if (content.Length > PreviewMaxChars)
            {
                content = content[..PreviewMaxChars];
                truncated = true;
            }

            PreviewText = truncated ? content + $"\n\n[... truncado — mostrando primeras {PreviewMaxLines} líneas]" : content;
            Logger.Log($"SetPreviewFileAsync: PreviewText set, length={PreviewText.Length}", "DEBUG");
        }
        catch (Exception ex)
        {
            PreviewText = "No se pudo leer el archivo.";
            Logger.LogError($"SetPreviewFileAsync: Error reading file", ex);
        }
    }

    public async Task CalculateTokensAsync(CancellationToken ct = default)
    {
        List<FileNode> selectedNodes;
        lock (_selectedNodesLock) 
        { 
            selectedNodes = _selectedNodes.ToList(); 
        }

        // Sin proyecto o sin archivos seleccionados: contadores a 0,
        // salvo que haya bloques de borrados/renombrados pendientes en el payload delta.
        if (string.IsNullOrEmpty(ProjectPath) || selectedNodes.Count == 0)
        {
            RawTokenCount = 0;
            SelectedFileCount = 0;
            bool hasChangeBlocks = !string.IsNullOrEmpty(ProjectPath)
                && CurrentOutputMode != OutputMode.FileMapOnly
                && _lastDiff != null && _lastDiff.HasBaseline
                && (_lastDiff.DeletedPaths.Count > 0 || _lastDiff.Renamed.Count > 0);
            if (!hasChangeBlocks)
            {
                OutputTokenCount = 0;
                Logger.Log("Zero files selected or no project. Token counters reset to 0.", "DEBUG");
                return;
            }

            var settingsDelta = _settingsService.LoadSettings();
            bool mdDelta = settingsDelta.OutputFormat.Equals("Markdown", StringComparison.OrdinalIgnoreCase);
            var changeSb = new StringBuilder();
            if (mdDelta)
            {
                if (_lastDiff!.Renamed.Count > 0)
                {
                    changeSb.AppendLine("## Renamed Files");
                    foreach (var r in _lastDiff.Renamed)
                        changeSb.AppendLine($"- `{r.OldRelativePath}` → `{r.NewRelativePath}`");
                }
                if (_lastDiff.DeletedPaths.Count > 0)
                {
                    changeSb.AppendLine("## Deleted Files");
                    foreach (var d in _lastDiff.DeletedPaths)
                        changeSb.AppendLine($"- `{d}`");
                }
            }
            else
            {
                if (_lastDiff!.Renamed.Count > 0)
                {
                    changeSb.AppendLine("<renamed-files>");
                    foreach (var r in _lastDiff.Renamed)
                        changeSb.AppendLine($"<rename from=\"{r.OldRelativePath}\" to=\"{r.NewRelativePath}\" />");
                    changeSb.AppendLine("</renamed-files>");
                }
                if (_lastDiff.DeletedPaths.Count > 0)
                {
                    changeSb.AppendLine("<deleted-files>");
                    foreach (var d in _lastDiff.DeletedPaths)
                        changeSb.AppendLine($"<file path=\"{d}\" />");
                    changeSb.AppendLine("</deleted-files>");
                }
            }
            int promptTokensDelta = SelectedPrompt != null && !string.IsNullOrWhiteSpace(SelectedPrompt.Content)
                ? TokenCounter.CountTokens(ProcessPromptTemplate(SelectedPrompt.Content, 0, 0) + "\n\n")
                : 0;
            OutputTokenCount = TokenCounter.CountTokens(changeSb.ToString()) + promptTokensDelta;
            return;
        }

        // Cargar configuración para saber qué formato usamos (XmlLike o Markdown)
        var settings = _settingsService.LoadSettings();
        bool isMarkdown = settings.OutputFormat.Equals("Markdown", StringComparison.OrdinalIgnoreCase);

        int totalRawTokens = 0;
        int totalWrapperTokens = 0;
        Logger.Log($"Starting token calculation for {selectedNodes.Count} files...");

        await Parallel.ForEachAsync(
            selectedNodes,
            new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount * 2, CancellationToken = ct },
            async (node, innerCt) =>
            {
                try
                {
                    if (node.IsBinary)
                    {
                        // Binarios: 0 tokens de contenido crudo; nunca pasar por caché ni FileContentReader
                        node.TokenCount = 0;
                        if (_includeBinariesInOutput)
                        {
                            var metadata = BinaryMetadataReader.Read(node.FullPath);
                            var binaryEntry = PayloadBuilder.FormatBinaryEntry(node, metadata, isMarkdown);
                            Interlocked.Add(ref totalWrapperTokens, TokenCounter.CountTokens(binaryEntry));
                        }
                        return;
                    }

                    // 1. Tokens del contenido crudo
                    var cached = _tokenCache.TryGet(node.FullPath);
                    if (cached.HasValue)
                    {
                        node.TokenCount = cached.Value;
                    }
                    else
                    {
                        var content = await FileContentReader.ReadTextAsync(node.FullPath, innerCt);
                        var count = TokenCounter.CountTokens(content);
                        node.TokenCount = count;
                        _tokenCache.Set(node.FullPath, count);
                    }
                    Interlocked.Add(ref totalRawTokens, node.TokenCount ?? 0);

                    // 2. Tokens de la sobrecarga (Wrapper) de este archivo según el formato
                    string wrapperOverhead;
                    if (isMarkdown)
                    {
                        var ext = Path.GetExtension(node.Name).TrimStart('.');
                        // Asumimos un "language hint" genérico de 5 letras promedio si no queremos calcularlo exacto
                        wrapperOverhead = $"\n### {node.RelativePath}\n\n```{ext}\n\n```\n";
                    }
                    else
                    {
                        wrapperOverhead = $"<file path=\"{node.RelativePath}\">\n\n</file>\n\n";
                    }
                    
                    var wrapperTokens = TokenCounter.CountTokens(wrapperOverhead);
                    Interlocked.Add(ref totalWrapperTokens, wrapperTokens);
                }
                catch (OperationCanceledException) { throw; }
                catch { node.TokenCount = 0; }
            });

        if (ct.IsCancellationRequested) return;

        // 3. Tokens del File Map (solo si el modo incluye mapa)
        int fileMapTokens = 0;
        if (CurrentOutputMode != OutputMode.ContentOnly)
        {
            var projectName = string.IsNullOrEmpty(ProjectPath) ? "Unknown" : Path.GetFileName(ProjectPath);
            var dummyBuilder = new PayloadBuilder(OutputMode.Both, projectName);
            var fileMapString = dummyBuilder.BuildFileMap(selectedNodes);

            // Si es Markdown, el PayloadBuilder añade "## File Map\n```\n...\n```\n## Files\n"
            if (isMarkdown)
            {
                fileMapString = $"## File Map\n\n```\n{fileMapString}```\n\n## Files\n";
            }

            fileMapTokens = TokenCounter.CountTokens(fileMapString);
        }

        // 4. Tokens del contenido (solo si el modo incluye contenido)
        int contentTokens = CurrentOutputMode != OutputMode.FileMapOnly
            ? totalRawTokens + totalWrapperTokens
            : 0;

        // 5. Tokens de la instrucción seleccionada + separador
        string processedPrompt = SelectedPrompt != null && !string.IsNullOrWhiteSpace(SelectedPrompt.Content)
            ? ProcessPromptTemplate(SelectedPrompt.Content, selectedNodes.Count, totalRawTokens)
            : string.Empty;
        int promptTokens = string.IsNullOrEmpty(processedPrompt)
            ? 0
            : TokenCounter.CountTokens(processedPrompt + "\n\n");

        // Actualizar UI
        RawTokenCount = totalRawTokens;
        SelectedFileCount = selectedNodes.Count;
        OutputTokenCount = fileMapTokens + contentTokens + promptTokens;
        
        Logger.Log($"Token calculation finished: Raw: {RawTokenCount}, Output: {OutputTokenCount}", "DEBUG");
        await _tokenCache.SaveAsync();
    }


    public record LoadProgress(string Message, int Percent);

    private void SetAllNodesCheckState(ObservableCollection<FileNode> nodes, CoreCheckState state)
    {
        // Solo necesitamos setear los nodos raíz; la propagación interna de FileNode se encarga del resto
        foreach (var node in nodes)
        {
            node.CheckState = state;
        }
    }

    public async Task RefreshProjectAsync()
    {
        if (string.IsNullOrEmpty(ProjectPath) || !Directory.Exists(ProjectPath)) return;

        try
        {
            Logger.Log("Refreshing project...");
            IsLoading = true;

            // 1. Guardar la selección actual
            var selectedPaths = new HashSet<string>();
            lock (_selectedNodesLock)
            {
                foreach (var node in _selectedNodes)
                {
                    selectedPaths.Add(node.FullPath);
                }
            }

            // 2. Limpiar UI temporalmente (evita mostrar output obsoleto tras el refresco)
            OutputText = "El output generado aparecerá aquí";
            PreviewText = "Proyecto actualizado. Seleccione un archivo para previsualizar.";
            PreviewFileName = string.Empty;
            PreviewMeta = string.Empty;
            PreviewHeaderVisibility = System.Windows.Visibility.Collapsed;

            foreach (var node in RootNodes)
            {
                UnsubscribeFromAllNodes(node);
            }
            RootNodes.Clear();
            lock (_selectedNodesLock) { _selectedNodes.Clear(); }

            // 3. Recargar reglas y escanear
            await _tokenCache.LoadAsync();
            await _gitIgnoreParser.LoadFromDirectoryAsync(ProjectPath, ".gitignore");
            await _codeBlastIgnoreParser.LoadFromDirectoryAsync(ProjectPath, ".codeblastignore");
            LoadExclusionRules(ProjectPath);

            var scanner = new FileSystemScanner(
                ProjectPath,
                _exclusionEngine,
                treatSvgAsBinary: _treatSvgAsBinary,
                allowBinarySelection: _includeBinariesInOutput);
            var nodes = await scanner.ScanAsync();

            foreach (var node in nodes)
            {
                SubscribeToAllNodes(node); 
            }

            RootNodes.AddRange(nodes);

            // 4. Restaurar selección anterior
            await Task.Run(() => RestoreSelection(RootNodes, selectedPaths));

            // 5. Recargar línea base y reaplicar estados de cambio
            await LoadSnapshotAndApplyDiffAsync(FlattenNodes(RootNodes).ToList());

            // 6. Relanzar verificaciones y cálculos
            ScheduleTokenRecalculation();
            _ = Task.Run(() => VerifyUnknownBinaryFilesAsync(nodes));

            IsLoading = false;
            Logger.Log("Project refreshed successfully.");
        }
        catch (Exception ex)
        {
            Logger.LogError("Error in RefreshProjectAsync", ex);
            IsLoading = false;
        }
    }

    private void RestoreSelection(IEnumerable<FileNode> nodes, HashSet<string> selectedPaths)
    {
        foreach (var node in nodes)
        {
            if (node.IsDirectory)
            {
                RestoreSelection(node.Children, selectedPaths);
            }
            else
            {
                // Si el archivo existía y estaba marcado, lo marcamos. 
                // Esto desencadenará automáticamente el bubbling hacia los padres.
                if (selectedPaths.Contains(node.FullPath))
                {
                    node.CheckState = CoreCheckState.Checked;
                }
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
