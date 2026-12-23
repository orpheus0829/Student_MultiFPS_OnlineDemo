using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEditor;


#pragma warning disable IDE0005
using Serilog = Meryel.Serilog;
#pragma warning restore IDE0005


#nullable enable


namespace Meryel.UnityCodeAssist.Editor
{

    public class AnalyzerPostProcessor : AssetPostprocessor
    {
        public static string OnGeneratedCSProject(string path, string content)
        {
            if (Assister.GetCodeEditor(false, out var isVisualStudio, out _, out _) && isVisualStudio)
                return content;

            var analyzerGroup = new StringBuilder();
            analyzerGroup.Append(NewLine);
            analyzerGroup.Append("  <!--This section is added by Unity Code Assist-->");
            analyzerGroup.Append(NewLine);
            analyzerGroup.Append("  <ItemGroup>");

            var prefix = $"{NewLine}    <Analyzer Include=\"{CommonTools.GetExternalReferencesPath().Replace('/', '\\')}\\";
            var suffix = $"\" />";

            foreach (var analyzer in Analyzers)
            {
                analyzerGroup.Append(prefix);
                analyzerGroup.Append(analyzer);
                analyzerGroup.Append(suffix);
            }

            analyzerGroup.Append(NewLine);
            analyzerGroup.Append("  </ItemGroup>");


            var matches = Regex.Matches(content, $"[{NewLine}]*</Project>");
            var index = matches.LastOrDefault(m => m.Success)?.Index ?? -1;

            if (index >= 0)
                content = content.Insert(index, analyzerGroup.ToString());

            return content;
        }

        private const string NewLine = "\r\n";

        private readonly static string[] Analyzers = new string[]
        {
#if MERYEL_UCA_LITE_VERSION
            "Meryel.UnityCodeAssist.AnalyzersLite.dll",
#else
            "Meryel.UnityCodeAssist.Analyzers.dll",
#endif
            "Meryel.UnityCodeAssist.Common.dll",
            "Meryel.UnityCodeAssist.Completion.dll",
            "Meryel.UnityCodeAssist.CompletionInternals.dll",
            "Meryel.UnityCodeAssist.Logger.dll",
            "Meryel.UnityCodeAssist.MQTTnet.dll",
            "Meryel.UnityCodeAssist.MQTTnet.Extensions.ManagedClient.dll",
            "Meryel.UnityCodeAssist.Newtonsoft.Json.dll",
            "Meryel.UnityCodeAssist.ProjectData.dll",
            "Meryel.UnityCodeAssist.RoslynAnalyzerManager.dll",
            "Meryel.UnityCodeAssist.Synchronizer.dll",
            "Meryel.UnityCodeAssist.SynchronizerModel.dll",
            "Meryel.UnityCodeAssist.VSIXLibrary.dll",
        };
    }
}
