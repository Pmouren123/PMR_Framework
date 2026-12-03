// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using PMR.UnityMCP.Editor.Services;
using PMR.UnityMCP.Editor.Settings;
using UnityEditor;
using UnityEngine;

namespace PMR.UnityMCP.Editor.Tools.Scripting
{
    internal enum ScriptCompilationStatus
    {
        Success,
        CompilationFailed,
        Unavailable
    }

    internal sealed class ScriptCompilationError
    {
        public int line;
        public int column;
        public string text;
        public string code;
    }

    internal sealed class ScriptCompilerAttempt
    {
        public string compiler;
        public string status;
        public string message;
    }

    internal sealed class ScriptCompilationResult
    {
        public ScriptCompilationStatus Status { get; private set; }
        public string CompilerName { get; private set; }
        public Assembly Assembly { get; private set; }
        public List<ScriptCompilationError> Errors { get; private set; }
        public string Message { get; private set; }
        public List<ScriptCompilerAttempt> Attempts { get; private set; }

        public static ScriptCompilationResult Success(string compilerName, Assembly assembly)
        {
            return new ScriptCompilationResult
            {
                Status = ScriptCompilationStatus.Success,
                CompilerName = compilerName,
                Assembly = assembly,
                Message = "Compiled successfully."
            };
        }

        public static ScriptCompilationResult CompilationFailed(
            string compilerName,
            List<ScriptCompilationError> errors,
            string message = null)
        {
            return new ScriptCompilationResult
            {
                Status = ScriptCompilationStatus.CompilationFailed,
                CompilerName = compilerName,
                Errors = errors ?? new List<ScriptCompilationError>(),
                Message = message ?? "Compilation failed."
            };
        }

        public static ScriptCompilationResult Unavailable(string compilerName, string message)
        {
            return new ScriptCompilationResult
            {
                Status = ScriptCompilationStatus.Unavailable,
                CompilerName = compilerName,
                Message = message ?? "Compiler unavailable."
            };
        }

        public ScriptCompilationResult WithAttempts(List<ScriptCompilerAttempt> attempts)
        {
            Attempts = attempts ?? new List<ScriptCompilerAttempt>();
            return this;
        }
    }

    internal interface IScriptCompiler
    {
        string Name { get; }
        ScriptCompilationResult Compile(string code);
    }

    internal static class ScriptCompilerPipeline
    {
        public static ScriptCompilationResult Compile(string code)
        {
            UnityAssemblyUtility.ResetCompiledAssemblyPathLookup();
            return Compile(code, CreateDefaultCompilers());
        }

        public static Task<ScriptCompilationResult> CompileAsync(string code)
        {
            UnityAssemblyUtility.ResetCompiledAssemblyPathLookup();
            return CompileAsync(code, CreateDefaultCompilers());
        }

        private static IScriptCompiler[] CreateDefaultCompilers()
        {
            return new IScriptCompiler[]
            {
                new RoslynCscScriptCompiler(),
                new CodeDomScriptCompiler()
            };
        }

        internal static ScriptCompilationResult Compile(string code, IEnumerable<IScriptCompiler> compilers)
        {
            var attempts = new List<ScriptCompilerAttempt>();
            ScriptCompilationResult lastUnavailable = null;

            foreach (var compiler in compilers ?? Array.Empty<IScriptCompiler>())
            {
                if (compiler == null)
                    continue;

                ScriptCompilationResult result;
                try
                {
                    result = compiler.Compile(code);
                }
                catch (Exception ex)
                {
                    result = ScriptCompilationResult.Unavailable(compiler.Name, ex.Message);
                }

                if (TryFinishCompilation(compiler.Name, result, attempts, ref lastUnavailable, out var finished))
                    return finished;
            }

            return (lastUnavailable ?? ScriptCompilationResult.Unavailable("none", "No script compiler was configured."))
                .WithAttempts(attempts);
        }

        internal static async Task<ScriptCompilationResult> CompileAsync(string code, IEnumerable<IScriptCompiler> compilers)
        {
            var attempts = new List<ScriptCompilerAttempt>();
            ScriptCompilationResult lastUnavailable = null;

            foreach (var compiler in compilers ?? Array.Empty<IScriptCompiler>())
            {
                if (compiler == null)
                    continue;

                ScriptCompilationResult result;
                try
                {
                    result = compiler is RoslynCscScriptCompiler roslyn
                        ? await roslyn.CompileAsync(code).ConfigureAwait(true)
                        : compiler is CodeDomScriptCompiler codeDom
                        ? await codeDom.CompileAsync(code).ConfigureAwait(true)
                        : compiler.Compile(code);
                }
                catch (Exception ex)
                {
                    result = ScriptCompilationResult.Unavailable(compiler.Name, ex.Message);
                }

                if (TryFinishCompilation(compiler.Name, result, attempts, ref lastUnavailable, out var finished))
                    return finished;
            }

            return (lastUnavailable ?? ScriptCompilationResult.Unavailable("none", "No script compiler was configured."))
                .WithAttempts(attempts);
        }

        private static bool TryFinishCompilation(
            string compilerName,
            ScriptCompilationResult result,
            List<ScriptCompilerAttempt> attempts,
            ref ScriptCompilationResult lastUnavailable,
            out ScriptCompilationResult finished)
        {
            attempts.Add(new ScriptCompilerAttempt
            {
                compiler = compilerName,
                status = result.Status.ToString(),
                message = result.Message
            });

            if (result.Status == ScriptCompilationStatus.Success)
            {
                PluginDebugLogger.Log($"[PMR MCP Server] execute_code compiled with {compilerName}.");
                finished = result.WithAttempts(attempts);
                return true;
            }

            if (result.Status == ScriptCompilationStatus.CompilationFailed)
            {
                PluginDebugLogger.Log($"[PMR MCP Server] execute_code compilation failed with {compilerName}.");
                finished = result.WithAttempts(attempts);
                return true;
            }

            lastUnavailable = result;
            PluginDebugLogger.Log($"[PMR MCP Server] {compilerName} unavailable for execute_code: {result.Message}");
            finished = null;
            return false;
        }
    }

    internal sealed class RoslynCscScriptCompiler : IScriptCompiler
    {
        private const int DefaultTimeoutMilliseconds = 15000;

        private readonly string _compilerHostPathOverride;
        private readonly string _cscPathOverride;
        private readonly string _monoLibRootOverride;
        private readonly int _timeoutMilliseconds;

        public string Name => "Roslyn";

        public RoslynCscScriptCompiler(
            string compilerHostPath = null,
            string cscPath = null,
            string monoLibRoot = null,
            int timeoutMilliseconds = DefaultTimeoutMilliseconds)
        {
            _compilerHostPathOverride = compilerHostPath;
            _cscPathOverride = cscPath;
            _monoLibRootOverride = monoLibRoot;
            _timeoutMilliseconds = timeoutMilliseconds <= 0 ? DefaultTimeoutMilliseconds : timeoutMilliseconds;
        }

        public ScriptCompilationResult Compile(string code)
        {
            return FinishCscOutcome(CompileToOutcome(code));
        }

        public async Task<ScriptCompilationResult> CompileAsync(string code)
        {
            if (!TryCreateCscSession(code, out var session, out var earlyResult))
                return earlyResult;

            CscOutcome outcome;
            try
            {
                var unityContext = SynchronizationContext.Current;
                outcome = await Task.Run(() =>
                {
                    var runResult = RunCsc(session);
                    try
                    {
                        unityContext?.Post(_ => EditorApplication.QueuePlayerLoopUpdate(), null);
                    }
                    catch
                    {
                    }

                    return runResult;
                }).ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                session.Cleanup();
                return ScriptCompilationResult.Unavailable(Name, ex.Message);
            }

            return FinishCscOutcome(outcome);
        }

        private CscOutcome CompileToOutcome(string code)
        {
            if (!TryCreateCscSession(code, out var session, out var earlyResult))
            {
                return new CscOutcome
                {
                    Result = earlyResult
                };
            }

            try
            {
                return RunCsc(session);
            }
            catch (Exception ex)
            {
                session.Cleanup();
                return new CscOutcome
                {
                    Result = ScriptCompilationResult.Unavailable(Name, ex.Message)
                };
            }
        }

        private bool TryCreateCscSession(string code, out CscSession session, out ScriptCompilationResult earlyResult)
        {
            session = null;
            if (!TryResolveToolchain(out var compilerHostPath, out var cscPath, out var monoLibRoot, out var toolchainError))
            {
                earlyResult = ScriptCompilationResult.Unavailable(Name, toolchainError);
                return false;
            }

            session = new CscSession
            {
                CompilerHostPath = compilerHostPath,
                CscPath = cscPath,
                Code = code ?? string.Empty,
                References = GetReferencePaths(monoLibRoot).ToArray(),
                TimeoutMilliseconds = _timeoutMilliseconds,
                TempRoot = Path.Combine(Path.GetTempPath(), "PMRExecuteCode", Guid.NewGuid().ToString("N"))
            };
            earlyResult = null;
            return true;
        }

        private ScriptCompilationResult FinishCscOutcome(CscOutcome outcome)
        {
            if (outcome == null)
                return ScriptCompilationResult.Unavailable(Name, "Roslyn csc produced no compilation outcome.");

            if (outcome.Result != null)
                return outcome.Result;

            try
            {
                if (string.IsNullOrEmpty(outcome.OutputPath) || !File.Exists(outcome.OutputPath))
                    return ScriptCompilationResult.Unavailable(Name, "Roslyn csc completed without producing an output assembly.");

                var assembly = UnityAssemblyUtility.LoadFromPath(outcome.OutputPath);
                return ScriptCompilationResult.Success(Name, assembly);
            }
            finally
            {
                outcome.Cleanup();
            }
        }

        private CscOutcome RunCsc(CscSession session)
        {
            Directory.CreateDirectory(session.TempRoot);

            var outcome = new CscOutcome { TempRoot = session.TempRoot };
            try
            {
                var sourcePath = Path.Combine(session.TempRoot, "Snippet.cs");
                var outputPath = Path.Combine(session.TempRoot, "Snippet_" + Guid.NewGuid().ToString("N") + ".dll");
                var responsePath = Path.Combine(session.TempRoot, "csc.rsp");

                File.WriteAllText(sourcePath, session.Code, Encoding.UTF8);
                File.WriteAllText(responsePath, BuildResponseFile(sourcePath, outputPath, session.References), Encoding.UTF8);

                var stdout = new StringBuilder();
                var stderr = new StringBuilder();
                var outputLock = new object();
                var psi = new ProcessStartInfo
                {
                    FileName = session.CompilerHostPath,
                    Arguments = BuildCompilerArguments(session.CscPath, responsePath),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = session.TempRoot
                };

                using (var process = new Process { StartInfo = psi })
                {
                    process.OutputDataReceived += (_, args) =>
                    {
                        if (args.Data == null)
                            return;
                        lock (outputLock)
                            stdout.AppendLine(args.Data);
                    };
                    process.ErrorDataReceived += (_, args) =>
                    {
                        if (args.Data == null)
                            return;
                        lock (outputLock)
                            stderr.AppendLine(args.Data);
                    };

                    try
                    {
                        process.Start();
                    }
                    catch (Exception ex)
                    {
                        outcome.Result = ScriptCompilationResult.Unavailable(Name, $"Failed to start Roslyn csc: {ex.Message}");
                        outcome.Cleanup();
                        return outcome;
                    }

                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();

                    if (!process.WaitForExit(session.TimeoutMilliseconds))
                    {
                        try { process.Kill(); }
                        catch { }
                        try { process.WaitForExit(2000); }
                        catch { }
                        outcome.Result = ScriptCompilationResult.Unavailable(
                            Name, $"Roslyn csc timed out after {session.TimeoutMilliseconds} ms.");
                        outcome.Cleanup();
                        return outcome;
                    }

                    process.WaitForExit();

                    string compilerOutput;
                    lock (outputLock)
                        compilerOutput = (stdout.ToString() + stderr.ToString()).Trim();

                    if (process.ExitCode != 0)
                    {
                        var errors = ParseDiagnostics(compilerOutput);
                        if (errors.Count == 0)
                        {
                            errors.Add(new ScriptCompilationError
                            {
                                line = 0,
                                column = 0,
                                text = string.IsNullOrEmpty(compilerOutput)
                                    ? $"Roslyn csc exited with code {process.ExitCode}."
                                    : compilerOutput,
                                code = "CS0000"
                            });
                        }

                        outcome.Result = ScriptCompilationResult.CompilationFailed(
                            Name, errors, "Roslyn csc reported compilation errors.");
                        outcome.Cleanup();
                        return outcome;
                    }
                }

                if (!File.Exists(outputPath))
                {
                    outcome.Result = ScriptCompilationResult.Unavailable(
                        Name, "Roslyn csc completed without producing an output assembly.");
                    outcome.Cleanup();
                    return outcome;
                }

                outcome.OutputPath = outputPath;
                return outcome;
            }
            catch
            {
                outcome.Cleanup();
                throw;
            }
        }

        private sealed class CscSession
        {
            public string CompilerHostPath;
            public string CscPath;
            public string Code;
            public string[] References;
            public int TimeoutMilliseconds;
            public string TempRoot;

            public void Cleanup()
            {
                if (string.IsNullOrEmpty(TempRoot))
                    return;

                try { Directory.Delete(TempRoot, true); }
                catch { }
                TempRoot = null;
            }
        }

        private sealed class CscOutcome
        {
            public ScriptCompilationResult Result;
            public string OutputPath;
            public string TempRoot;

            public void Cleanup()
            {
                if (string.IsNullOrEmpty(TempRoot))
                    return;

                try { Directory.Delete(TempRoot, true); }
                catch { }
                TempRoot = null;
            }
        }

        internal bool TryResolveToolchain(
            out string compilerHostPath,
            out string cscPath,
            out string monoLibRoot,
            out string error)
        {
            compilerHostPath = _compilerHostPathOverride;
            cscPath = _cscPathOverride;
            monoLibRoot = _monoLibRootOverride;

            if (string.IsNullOrEmpty(compilerHostPath) || string.IsNullOrEmpty(cscPath))
                TryResolvePreferredCompilerHost(out compilerHostPath, out cscPath);
            if (string.IsNullOrEmpty(monoLibRoot))
                monoLibRoot = FindFirstExisting(GetMonoLibRootCandidates());

            if (string.IsNullOrEmpty(compilerHostPath))
            {
                error = "Unity Roslyn compiler host executable was not found.";
                return false;
            }

            if (string.IsNullOrEmpty(cscPath))
            {
                error = "Unity Roslyn compiler was not found.";
                return false;
            }

            if (string.IsNullOrEmpty(monoLibRoot))
            {
                error = "Unity Mono reference profile was not found.";
                return false;
            }

            error = null;
            return true;
        }

        private static string BuildResponseFile(string sourcePath, string outputPath, IEnumerable<string> references)
        {
            var sb = new StringBuilder();
            sb.AppendLine("-nologo");
            sb.AppendLine("-target:library");
            sb.AppendLine("-langversion:preview");
            sb.AppendLine("-nostdlib");
            sb.AppendLine("-optimize-");
            sb.AppendLine("-debug-");
            sb.AppendLine("-unsafe-");
            sb.AppendLine("-out:" + QuoteResponseFileValue(outputPath));

            foreach (var reference in references ?? Array.Empty<string>())
                sb.AppendLine("-r:" + QuoteResponseFileValue(reference));

            sb.AppendLine(QuoteResponseFileValue(sourcePath));
            return sb.ToString();
        }

        private static string BuildCompilerArguments(string cscPath, string responsePath)
        {
            var sharedFlag = string.Equals(Path.GetFileName(cscPath), "csc.dll", StringComparison.OrdinalIgnoreCase)
                ? " /shared:false"
                : string.Empty;
            return $"{QuoteArgument(cscPath)} -noconfig{sharedFlag} @{QuoteArgument(responsePath)}";
        }

        private static bool TryResolvePreferredCompilerHost(out string compilerHostPath, out string cscPath)
        {
            foreach (var root in GetUnityToolRoots())
            {
                var monoPath = Path.Combine(root, "MonoBleedingEdge", "bin", MonoExecutableName());
                var cscExePath = Path.Combine(root, "MonoBleedingEdge", "lib", "mono", "msbuild", "Current", "bin", "Roslyn", "csc.exe");
                if (File.Exists(monoPath) && File.Exists(cscExePath))
                {
                    compilerHostPath = monoPath;
                    cscPath = cscExePath;
                    return true;
                }
            }

            compilerHostPath = FindFirstExisting(GetDotnetCandidates());
            cscPath = FindFirstExisting(GetCscDllCandidates());
            return !string.IsNullOrEmpty(compilerHostPath) && !string.IsNullOrEmpty(cscPath);
        }

        private static IEnumerable<string> GetReferencePaths(string monoLibRoot)
        {
            var references = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var assembly in UnityAssemblyUtility.GetLoadedAssemblies())
            {
                if (assembly.IsDynamic)
                    continue;

                try
                {
                    var location = UnityAssemblyUtility.GetLoadedAssemblyPath(assembly);
                    if (string.IsNullOrEmpty(location) || !File.Exists(location))
                        continue;

                    var identity = assembly.GetName().FullName;
                    if (!string.IsNullOrEmpty(identity) && !references.ContainsKey(identity))
                        references.Add(identity, location);
                }
                catch
                {
                }
            }

            AddProfileReferenceIfMissing(references, monoLibRoot, "mscorlib.dll");
            AddProfileReferenceIfMissing(references, monoLibRoot, "System.dll");
            AddProfileReferenceIfMissing(references, monoLibRoot, "System.Core.dll");

            return references.Values
                .Where(path => !string.IsNullOrEmpty(path) && File.Exists(path))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        private static void AddProfileReferenceIfMissing(
            IDictionary<string, string> references,
            string monoLibRoot,
            string fileName)
        {
            if (references.Values.Any(path =>
                    string.Equals(Path.GetFileName(path), fileName, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            var path = Path.Combine(monoLibRoot, fileName);
            if (File.Exists(path))
                references[fileName] = path;
        }

        private static List<ScriptCompilationError> ParseDiagnostics(string output)
        {
            var errors = new List<ScriptCompilationError>();
            if (string.IsNullOrEmpty(output))
                return errors;

            var withLocation = new Regex(
                @"^(?<file>.+?)\((?<line>\d+),(?<column>\d+)\):\s*(?<severity>error|warning)\s*(?<code>CS\d+):\s*(?<text>.*)$",
                RegexOptions.IgnoreCase);
            var withoutLocation = new Regex(
                @"^(?<severity>error|warning)\s*(?<code>CS\d+):\s*(?<text>.*)$",
                RegexOptions.IgnoreCase);

            foreach (var rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = rawLine.Trim();
                var match = withLocation.Match(line);
                if (!match.Success)
                    match = withoutLocation.Match(line);
                if (!match.Success ||
                    !string.Equals(match.Groups["severity"].Value, "error", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                int.TryParse(match.Groups["line"].Value, out var lineNumber);
                int.TryParse(match.Groups["column"].Value, out var columnNumber);
                errors.Add(new ScriptCompilationError
                {
                    line = lineNumber,
                    column = columnNumber,
                    code = match.Groups["code"].Value,
                    text = match.Groups["text"].Value
                });
            }

            return errors;
        }

        private static IEnumerable<string> GetDotnetCandidates()
        {
            foreach (var root in GetUnityToolRoots())
                yield return Path.Combine(root, "NetCoreRuntime", DotnetExecutableName());
        }

        private static IEnumerable<string> GetCscDllCandidates()
        {
            foreach (var root in GetUnityToolRoots())
                yield return Path.Combine(root, "DotNetSdkRoslyn", "csc.dll");
        }

        private static IEnumerable<string> GetMonoLibRootCandidates()
        {
            var platformSuffix = GetMonoPlatformSuffix();
            foreach (var root in GetUnityToolRoots())
            {
                var monoRoot = Path.Combine(root, "MonoBleedingEdge", "lib", "mono");
                yield return Path.Combine(monoRoot, "net_4_x-" + platformSuffix);
                yield return Path.Combine(monoRoot, "unityjit-" + platformSuffix);
                yield return Path.Combine(monoRoot, "unity");
                yield return Path.Combine(monoRoot, "4.8-api");
                yield return Path.Combine(monoRoot, "4.7.2-api");
                yield return Path.Combine(monoRoot, "4.7.1-api");
            }
        }

        private static IEnumerable<string> GetUnityToolRoots()
        {
            var roots = new List<string>();
            var applicationContentsPath = EditorApplication.applicationContentsPath;
            AddRoot(roots, applicationContentsPath);

            try
            {
                var directory = new DirectoryInfo(applicationContentsPath);
                if (string.Equals(directory.Name, "Resources", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(directory.Name, "Scripting", StringComparison.OrdinalIgnoreCase))
                {
                    AddRoot(roots, directory.Parent?.FullName);
                    AddRoot(roots, directory.Parent?.Parent?.FullName);
                }
            }
            catch
            {
            }

            var baseRoots = roots.ToArray();
            for (var i = 0; i < baseRoots.Length; i++)
            {
                var root = baseRoots[i];
                AddRoot(roots, Path.Combine(root, "Resources", "Scripting"));
            }

            return roots;
        }

        private static void AddRoot(List<string> roots, string path)
        {
            if (string.IsNullOrEmpty(path))
                return;

            string normalized;
            try { normalized = Path.GetFullPath(path); }
            catch { return; }

            if (!roots.Any(existing => string.Equals(existing, normalized, StringComparison.OrdinalIgnoreCase)))
                roots.Add(normalized);
        }

        private static string GetMonoPlatformSuffix()
        {
            switch (Application.platform)
            {
                case RuntimePlatform.WindowsEditor:
                    return "win32";
                case RuntimePlatform.LinuxEditor:
                    return "linux";
                default:
                    return "macos";
            }
        }

        private static string DotnetExecutableName()
        {
            return Application.platform == RuntimePlatform.WindowsEditor ? "dotnet.exe" : "dotnet";
        }

        private static string MonoExecutableName()
        {
            return Application.platform == RuntimePlatform.WindowsEditor ? "mono.exe" : "mono";
        }

        private static string FindFirstExisting(IEnumerable<string> candidates)
        {
            foreach (var candidate in candidates)
            {
                if (!string.IsNullOrEmpty(candidate) && (File.Exists(candidate) || Directory.Exists(candidate)))
                    return candidate;
            }

            return null;
        }

        private static string QuoteArgument(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\"", "\\\"") + "\"";
        }

        private static string QuoteResponseFileValue(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\"", "\\\"") + "\"";
        }
    }

    internal sealed class CodeDomScriptCompiler : IScriptCompiler
    {
        private static Type _providerType;
        private static Type _paramsType;
        private static bool _typesResolved;
        private static string _typeLoadError;

        public string Name => "CodeDom";

        public ScriptCompilationResult Compile(string code)
        {
            if (!EnsureCodeDomTypes())
                return ScriptCompilationResult.Unavailable(Name, _typeLoadError);
            return CompilePrepared(code, CaptureReferencePaths());
        }

        public async Task<ScriptCompilationResult> CompileAsync(string code)
        {
            // Unity assembly enumeration and path lookup must happen on main.
            if (!EnsureCodeDomTypes())
                return ScriptCompilationResult.Unavailable(Name, _typeLoadError);
            var references = CaptureReferencePaths();
            return await Task.Run(() => CompilePrepared(code, references)).ConfigureAwait(true);
        }

        private static string[] CaptureReferencePaths()
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var assembly in UnityAssemblyUtility.GetLoadedAssemblies())
            {
                if (assembly.IsDynamic) continue;
                try
                {
                    var path = UnityAssemblyUtility.GetLoadedAssemblyPath(assembly);
                    if (!string.IsNullOrEmpty(path) && File.Exists(path)) paths.Add(path);
                }
                catch { }
            }
            return paths.ToArray();
        }

        private ScriptCompilationResult CompilePrepared(string code, string[] references)
        {

            var provider = Activator.CreateInstance(_providerType);
            try
            {
                var parameters = Activator.CreateInstance(_paramsType);
                _paramsType.GetProperty("GenerateInMemory")?.SetValue(parameters, true, null);
                _paramsType.GetProperty("GenerateExecutable")?.SetValue(parameters, false, null);
                _paramsType.GetProperty("TreatWarningsAsErrors")?.SetValue(parameters, false, null);

                var referencedAssembliesProperty = _paramsType.GetProperty("ReferencedAssemblies");
                var referencedAssemblies = referencedAssembliesProperty?.GetValue(parameters, null);
                var addMethod = referencedAssemblies?.GetType().GetMethod("Add", new[] { typeof(string) });

                foreach (var path in references)
                    addMethod?.Invoke(referencedAssemblies, new object[] { path });

                var compileMethod = _providerType.GetMethod("CompileAssemblyFromSource", new[] { _paramsType, typeof(string[]) });
                var results = compileMethod?.Invoke(provider, new object[] { parameters, new[] { code } });
                if (results == null)
                    return ScriptCompilationResult.Unavailable(Name, "CodeDom returned a null compilation result.");

                var resultsType = results.GetType();
                var errors = resultsType.GetProperty("Errors")?.GetValue(results, null);
                var hasErrors = (bool)(errors?.GetType().GetProperty("HasErrors")?.GetValue(errors, null) ?? false);

                if (hasErrors)
                    return ScriptCompilationResult.CompilationFailed(Name, GetCodeDomErrors(errors), "CodeDom reported compilation errors.");

                var compiledAssembly = resultsType.GetProperty("CompiledAssembly")?.GetValue(results, null) as Assembly;
                return compiledAssembly == null
                    ? ScriptCompilationResult.Unavailable(Name, "CodeDom did not return a compiled assembly.")
                    : ScriptCompilationResult.Success(Name, compiledAssembly);
            }
            finally
            {
                if (provider is IDisposable disposable)
                    disposable.Dispose();
            }
        }

        private static List<ScriptCompilationError> GetCodeDomErrors(object errors)
        {
            var errorList = new List<ScriptCompilationError>();
            foreach (var error in (IEnumerable)errors)
            {
                var errorType = error.GetType();
                var isWarning = (bool)(errorType.GetProperty("IsWarning")?.GetValue(error, null) ?? false);
                if (isWarning)
                    continue;

                errorList.Add(new ScriptCompilationError
                {
                    line = (int)(errorType.GetProperty("Line")?.GetValue(error, null) ?? 0),
                    column = (int)(errorType.GetProperty("Column")?.GetValue(error, null) ?? 0),
                    code = errorType.GetProperty("ErrorNumber")?.GetValue(error, null)?.ToString(),
                    text = errorType.GetProperty("ErrorText")?.GetValue(error, null)?.ToString() ?? "Unknown error"
                });
            }

            return errorList;
        }

        private static bool EnsureCodeDomTypes()
        {
            if (_typesResolved)
                return _providerType != null;

            _typesResolved = true;

            try
            {
                _providerType = Type.GetType("Microsoft.CSharp.CSharpCodeProvider, System");
                _paramsType = Type.GetType("System.CodeDom.Compiler.CompilerParameters, System");

                if (_providerType == null || _paramsType == null)
                {
                    try
                    {
                        var codeDomAssembly = Assembly.Load("System.CodeDom");
                        _providerType = _providerType ?? codeDomAssembly.GetType("Microsoft.CSharp.CSharpCodeProvider");
                        _paramsType = _paramsType ?? codeDomAssembly.GetType("System.CodeDom.Compiler.CompilerParameters");
                    }
                    catch
                    {
                    }
                }

                if (_providerType == null || _paramsType == null)
                {
                    foreach (var assembly in UnityAssemblyUtility.GetLoadedAssemblies())
                    {
                        if (assembly.IsDynamic)
                            continue;

                        try
                        {
                            _providerType = _providerType ?? assembly.GetType("Microsoft.CSharp.CSharpCodeProvider");
                            _paramsType = _paramsType ?? assembly.GetType("System.CodeDom.Compiler.CompilerParameters");
                            if (_providerType != null && _paramsType != null)
                                break;
                        }
                        catch
                        {
                        }
                    }
                }

                if (_providerType == null || _paramsType == null)
                {
                    _typeLoadError = "CSharpCodeProvider or CompilerParameters types not found in any loaded assembly";
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                _typeLoadError = ex.Message;
                return false;
            }
        }
    }
}
