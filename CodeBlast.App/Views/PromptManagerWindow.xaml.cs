using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CodeBlast.Core.Models;
using CodeBlast.Core.Services;

namespace CodeBlast.App.Views;

public partial class PromptManagerWindow : Window
{
    private readonly PromptRepository _repo;
    private readonly ObservableCollection<PromptTemplate> _prompts;
    private PromptTemplate? _currentPrompt;
    private bool _isUpdatingUI;

    public PromptManagerWindow(PromptRepository repo)
    {
        InitializeComponent();
        _repo = repo;
        _prompts = _repo.GetPrompts();
        PromptsList.ItemsSource = _prompts;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();
    private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

    private void PromptsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _currentPrompt = PromptsList.SelectedItem as PromptTemplate;
        
        _isUpdatingUI = true;
        if (_currentPrompt != null)
        {
            bool isEmptyPrompt = _currentPrompt.Id == PromptRepository.EmptyPromptId;
            
            // Bloquea el panel y el botón de eliminar si es el prompt vacío
            EditorPanel.IsEnabled = !isEmptyPrompt;
            DeleteBtn.IsEnabled = !isEmptyPrompt;

            NameTextBox.Text = _currentPrompt.Name;
            ContentTextBox.Text = _currentPrompt.Content;
        }
        else
        {
            EditorPanel.IsEnabled = false;
            DeleteBtn.IsEnabled = false;
            NameTextBox.Text = string.Empty;
            ContentTextBox.Text = string.Empty;
        }
        _isUpdatingUI = false;
    }

    private void Editor_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingUI || _currentPrompt == null) return;

        // Actualizar el modelo en tiempo real
        _currentPrompt.Name = NameTextBox.Text;
        _currentPrompt.Content = ContentTextBox.Text;
    }

    private void AddNew_Click(object sender, RoutedEventArgs e)
    {
        var newPrompt = new PromptTemplate { Name = "Nueva Plantilla", Content = "Escribe tu instrucción aquí..." };
        _prompts.Add(newPrompt);
        PromptsList.SelectedItem = newPrompt;
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_currentPrompt != null)
        {
            _prompts.Remove(_currentPrompt);
        }
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var btn = sender as System.Windows.Controls.Button;
        if (btn != null) btn.IsEnabled = false;

        await _repo.SaveAsync();
        
        if (btn != null)
        {
            btn.Content = "✓ Guardado";
            await System.Threading.Tasks.Task.Delay(1000);
            btn.Content = "💾 Guardar Cambios";
            btn.IsEnabled = true;
        }
    }
    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        var result = System.Windows.MessageBox.Show(
            "¿Deseas restaurar las plantillas por defecto? Esto sobreescribirá cualquier cambio que hayas hecho en ellas. Tus plantillas personalizadas no se borrarán.",
            "Restaurar Plantillas",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result == MessageBoxResult.Yes)
        {
            await _repo.RestoreDefaultsAsync();
            // Refrescar selección
            if (_currentPrompt != null)
            {
                PromptsList.SelectedItem = null;
                PromptsList.SelectedItem = _currentPrompt;
            }
        }
    }
}
