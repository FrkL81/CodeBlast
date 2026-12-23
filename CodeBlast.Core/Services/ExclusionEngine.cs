using System;
using CodeBlast.Core.Models;

namespace CodeBlast.Core.Services;

public class ExclusionEngine
{
    private readonly GitIgnoreParser _gitIgnoreParser;
    private readonly GitIgnoreParser _codeBlastIgnoreParser;
    private readonly CustomRulesService _customRulesService;
    private bool _respectGitIgnore = true;
    private bool _respectCodeBlastIgnore = true;

    public ExclusionEngine(GitIgnoreParser gitIgnoreParser, CustomRulesService customRulesService)
        : this(gitIgnoreParser, new GitIgnoreParser(), customRulesService)
    {
    }

    public ExclusionEngine(
        GitIgnoreParser gitIgnoreParser,
        GitIgnoreParser codeBlastIgnoreParser,
        CustomRulesService customRulesService)
    {
        _gitIgnoreParser = gitIgnoreParser;
        _codeBlastIgnoreParser = codeBlastIgnoreParser;
        _customRulesService = customRulesService;
    }

    public void SetRespectGitIgnore(bool value)
    {
        _respectGitIgnore = value;
    }

    public void SetRespectCodeBlastIgnore(bool value)
    {
        _respectCodeBlastIgnore = value;
    }

    public bool IsExcluded(string fullPath, string relativePath, bool isDirectory)
    {
        bool excluded = false;
        IgnoreMatch cbMatch = IgnoreMatch.None;

        // 1. .gitignore
        if (_respectGitIgnore)
        {
            var gitMatch = _gitIgnoreParser.Evaluate(relativePath, isDirectory);
            if (gitMatch == IgnoreMatch.Ignore) excluded = true;
            else if (gitMatch == IgnoreMatch.Unignore) excluded = false;
        }

        // 2. .codeblastignore (se evalúa después: ! puede rescatar rutas de .gitignore)
        if (_respectCodeBlastIgnore)
        {
            cbMatch = _codeBlastIgnoreParser.Evaluate(relativePath, isDirectory);
            if (cbMatch == IgnoreMatch.Ignore) excluded = true;
            else if (cbMatch == IgnoreMatch.Unignore) excluded = false;
        }

        // 3. GlobalExclusions / reglas locales, salvo negación explícita en .codeblastignore
        if (cbMatch != IgnoreMatch.Unignore && _customRulesService.IsExcluded(relativePath, isDirectory))
        {
            return true;
        }

        return excluded;
    }

    public bool ShouldTraverseDirectory(string fullPath, string relativePath)
    {
        if (!IsExcluded(fullPath, relativePath, true)) return true;

        bool isGloballyExcluded = _customRulesService.IsExcluded(relativePath, true);
        if (_respectCodeBlastIgnore &&
            _codeBlastIgnoreParser.HasNegationUnder(relativePath, allowUnanchored: !isGloballyExcluded))
        {
            return true;
        }
        return false;
    }
}
