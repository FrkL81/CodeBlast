using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CodeBlast.Core.Models;

namespace CodeBlast.Core.Services;

public class PromptRepository
{
    public const string EmptyPromptId = "00000000-0000-0000-0000-000000000000";

    private readonly string _promptsPath;
    private ObservableCollection<PromptTemplate> _prompts = new();

    public PromptRepository()
    {
        var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var codeBlastPath = Path.Combine(appDataPath, "CodeBlast");
        _promptsPath = Path.Combine(codeBlastPath, "prompts.json");

        if (!Directory.Exists(codeBlastPath))
        {
            Directory.CreateDirectory(codeBlastPath);
        }
    }

    public ObservableCollection<PromptTemplate> GetPrompts() => _prompts;

    public async Task LoadAsync()
    {
        if (!File.Exists(_promptsPath))
        {
            LoadDefaultPrompts();
            await SaveAsync();
            return;
        }

        try
        {
            var json = await File.ReadAllTextAsync(_promptsPath);
            var loaded = JsonSerializer.Deserialize<List<PromptTemplate>>(json);
            
            _prompts.Clear();
            if (loaded != null && loaded.Count > 0)
            {
                // Buscar si existe el prompt vacío y extraerlo
                var emptyPrompt = loaded.FirstOrDefault(p => p.Id == EmptyPromptId);
                if (emptyPrompt != null) loaded.Remove(emptyPrompt);
                
                // Si no existía (porque es una versión vieja), crearlo
                if (emptyPrompt == null) emptyPrompt = new PromptTemplate { Id = EmptyPromptId, Name = "--- Sin instrucción ---", Content = "" };

                // Insertar el prompt vacío SIEMPRE en la primera posición
                _prompts.Add(emptyPrompt);

                // Añadir el resto
                foreach (var p in loaded) _prompts.Add(p);
            }
            else
            {
                LoadDefaultPrompts();
            }
        }
        catch
        {
            LoadDefaultPrompts();
        }
    }

    public async Task SaveAsync()
    {
        try
        {
            var options = new JsonSerializerOptions { WriteIndented = true };
            var json = JsonSerializer.Serialize(_prompts, options);
            await File.WriteAllTextAsync(_promptsPath, json);
        }
        catch (Exception ex)
        {
            Logger.LogError("Error saving prompts.json", ex);
        }
    }

    private List<PromptTemplate> GetDefaultTemplates()
    {
        return new List<PromptTemplate>
        {
            new PromptTemplate { Id = EmptyPromptId, Name = "--- Sin instrucción ---", Content = "" },

            new PromptTemplate { Name = "🐛 Depuración de Código", Content = """
Actúa como un Ingeniero de Software Senior. A continuación, te proporciono un contexto con {{FileCount}} documentos seleccionados del proyecto "{{ProjectName}}".

Tu misión es diagnosticar y corregir un error en el sistema.

DESCRIPCIÓN DEL PROBLEMA:
[Describe aquí el error, pega el stack trace o el comportamiento inesperado]

PROCESO DE RAZONAMIENTO:
1. PLANIFICACIÓN: Revisa el File Map para entender la estructura y dime qué archivos contienen la causa.
2. INVESTIGACIÓN: Analiza el contenido y rastrea el flujo de datos.
3. HIPÓTESIS: Formula una hipótesis clara sobre la causa raíz.

SOLUCIÓN FINAL:
Proporciona el parche de código preciso indicando el archivo.
""" },
            new PromptTemplate { Name = "🏗️ Refactorización", Content = "Actúa como un Arquitecto de Software experto. Te entrego un contexto con {{FileCount}} documentos de \"{{ProjectName}}\".\n\nOBJETIVO:\nDeseo refactorizar o modernizar el sistema.\n[Explica aquí qué deseas refactorizar]\n\nINSTRUCCIONES:\n1. Analiza dependencias.\n2. Identifica Code Smells.\n3. Genera el código refactorizado y limpio." },
            new PromptTemplate { Name = "🛡️ Auditoría de Seguridad", Content = "Actúa como un Especialista en Ciberseguridad (SecOps). Revisa los {{FileCount}} documentos de \"{{ProjectName}}\".\n\nOBJETIVO:\nBusca vulnerabilidades (inyecciones, autenticación, memoria).\nClasifícalas por riesgo y proporciona el código corregido para parchearlas." },
            new PromptTemplate { Name = "📚 Escribir Documentación", Content = "Actúa como un Technical Writer. Tienes {{FileCount}} documentos de \"{{ProjectName}}\".\n\nOBJETIVO:\n[Elige: Escribir README / Documentar API]\n\nINSTRUCCIONES:\nAnaliza el código y redacta la documentación en Markdown limpio y profesional con ejemplos de uso." },
            new PromptTemplate { Name = "🧪 Generación de Pruebas (Tests)", Content = "Actúa como un Ingeniero de Pruebas (QA / SDET). Te proporciono {{FileCount}} documentos de \"{{ProjectName}}\".\n\nOBJETIVO:\nEscribir pruebas unitarias o de integración robustas para este código.\n\nINSTRUCCIONES:\n1. Cubre los caminos felices (happy paths) y casos límite (edge cases).\n2. Utiliza convenciones estándar (Arrange, Act, Assert).\n3. Devuelve únicamente el código de las pruebas." },
            new PromptTemplate { Name = "📖 Análisis de Guion/Trama", Content = "Actúa como un Editor Literario profesional. Te presento {{FileCount}} documentos de \"{{ProjectName}}\".\n\nOBJETIVO:\nTengo dudas sobre la coherencia de la historia.\n[Describe tu duda aquí]\n\nINSTRUCCIONES:\nLee el contexto e identifica agujeros de trama. Sugiere 3 rumbos distintos para resolver el conflicto." },
            new PromptTemplate { Name = "🎭 Corrección de Estilo", Content = "Actúa como un Corrector de Estilo. Tienes {{FileCount}} documentos de \"{{ProjectName}}\".\n\nOBJETIVO:\nBusca inconsistencias tonales y gramaticales sin alterar la intención original. Presenta tus hallazgos citando el documento." },
            new PromptTemplate { Name = "🏛️ Auditoría Legal", Content = "Actúa como un Abogado Corporativo Senior. Te proporciono {{FileCount}} documentos de \"{{ProjectName}}\".\n\nOBJETIVO:\nRevisa en busca de riesgos, vacíos legales y contradicciones. Genera una MATRIZ DE RIESGOS y sugiere redacciones alternativas para blindar las cláusulas." },
            new PromptTemplate { Name = "📊 Resumen de Requisitos", Content = "Actúa como un Analista de Sistemas. Te paso {{FileCount}} documentos de \"{{ProjectName}}\".\n\nOBJETIVO:\nSintetiza la visión general, extrae los requisitos funcionales/no funcionales y lista las decisiones pendientes en formato ejecutivo." }
        };
    }

    private void LoadDefaultPrompts()
    {
        _prompts.Clear();
        foreach (var def in GetDefaultTemplates())
        {
            _prompts.Add(def);
        }
    }

    public async Task RestoreDefaultsAsync()
    {
        var defaults = GetDefaultTemplates();
        foreach (var def in defaults)
        {
            var existing = _prompts.FirstOrDefault(p => p.Id == def.Id || p.Name == def.Name);
            if (existing != null)
            {
                existing.Content = def.Content; // Restaura el contenido original
            }
            else
            {
                _prompts.Add(def); // Lo re-agrega si el usuario lo había borrado
            }
        }
        await SaveAsync();
    }
}
