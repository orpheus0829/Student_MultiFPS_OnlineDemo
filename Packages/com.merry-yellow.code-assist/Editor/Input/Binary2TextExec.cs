using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;


#pragma warning disable IDE0005
using Serilog = Meryel.Serilog;
#pragma warning restore IDE0005


#nullable enable


namespace Meryel.UnityCodeAssist.Editor.Input
{
    public class Binary2TextExec : EditorToolExec
    {
        public Binary2TextExec() : base("binary2text") { }

        public int Exec(string filePath, string outPath, string options)
        {
            var args = string.Format(@"""{0}"" ""{1}"" {2}", filePath, outPath, options);
            return Exec(args);
        }

        public int Exec(string filePath, string outPath, bool detailed = false, bool largeBinaryHashOnly = false, bool hexFloat = false)
        {
            var args = string.Format(@"""{0}"" ""{1}""", filePath, outPath);

            if (detailed)
                args += " -detailed";
            if (largeBinaryHashOnly)
                args += " -largebinaryhashonly";
            if (hexFloat)
                args += " -hexfloat";

            return Exec(args);
        }
    }

    public class EditorToolExec
    {
        protected string mEditorPath;

        protected string mToolsPath;

        protected string mExecFname;

        protected string mExecFullPath;

        private string? mOutput;

        public string? Output
        {
            get { return mOutput; }
        }

        public EditorToolExec(string mExecFname)
        {
            mEditorPath = Path.GetDirectoryName(EditorApplication.applicationPath);
            mToolsPath = Path.Combine(mEditorPath, @"Data/Tools");
            this.mExecFname = mExecFname;
            var files = Directory.GetFiles(mEditorPath, mExecFname + "*", SearchOption.AllDirectories);

            if (files.Length == 0)
                Serilog.Log.Error("{App} app couldn't be found at {Path}", mExecFname, mEditorPath);

            mExecFullPath = files[0];
        }

        public int Exec(string arg)
        {
            int exitCode = -1;

            try
            {
                using var process = new Process();
                process.StartInfo.FileName = mExecFullPath;
                process.StartInfo.Arguments = arg;
                process.StartInfo.UseShellExecute = false;
                process.StartInfo.RedirectStandardOutput = true;
                process.StartInfo.CreateNoWindow = true;
                process.Start();
                mOutput = process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                exitCode = process.ExitCode;
                process.Close();
            }
            catch (Exception e)
            {
                Serilog.Log.Error(e, "Exception while running process at {Scope}.{Location}", nameof(EditorToolExec), nameof(Exec));
            }

            return exitCode;
        }
    }
}
