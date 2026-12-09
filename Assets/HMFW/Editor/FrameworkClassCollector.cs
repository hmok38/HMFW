using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using HMFW.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets.Build.DataBuilders;
using UnityEditor.Build;
using UnityEditor.Build.Pipeline;
using UnityEditor.Compilation;
using UnityEngine;

namespace HMFW.Editor
{
    /// <summary>收集框架子类，校对运行时清单并生成裁剪保护配置。</summary>
    internal sealed partial class FrameworkClassCollector : BuildPlayerProcessor
    {
        private const string Output = "Assets/HMFWGenerated";
        private const string ResourcesFolder = Output + "/Resources";
        internal const string EditModeRequiredMessage = "请退出播放模式后再收集框架子类。";

        /// <summary>从当前目标的同一批类型生成母包清单、裁剪配置和可选的热更副本。</summary>
        internal static List<string> Collect(string folder, bool requireExistingCopies = false)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new BuildFailedException(EditModeRequiredMessage);
            }

            var preserved = new HashSet<Type>();
            var files = new Dictionary<string, string>();
            var hotPaths = new List<string>();
            var lists = CollectClassLists(preserved);
            foreach (var pair in lists)
            {
                var json = JsonConvert.SerializeObject(pair.Value, Formatting.Indented);
                files.Add($"{ResourcesFolder}/{pair.Key}.json", json);
                if (folder.Length == 0) continue;
                var path = $"{folder}/{pair.Key}.json";
                if (requireExistingCopies && (!File.Exists(path) || string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path))))
                    throw new BuildFailedException($"AA 已经选好本次构建的资源，缺少清单 {path}。请在「{ClassDataUtility.Menu}」中保存并收集后重新构建。");
                files.Add(path, json);
                hotPaths.Add(path);
            }
            files.Add($"{Output}/link.xml", LinkXml(preserved));
            var changed = WriteFiles(files);
            if (changed.Count > 0)
            {
                // 首次生成时让 Unity 一并导入新目录。后续打资源时只导入发生变化的文件。
                if (changed.Any(path => !AssetDatabase.IsValidFolder(Path.GetDirectoryName(path).Replace('\\', '/'))))
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                else
                    foreach (var path in changed) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            return hotPaths;
        }

        [InitializeOnLoadMethod]
        private static void RegisterEditorCallbacks()
        {
            EditorApplication.playModeStateChanged += CheckBeforePlay;
            // AA 会在打开增量构建窗口时检查静态分组。脚本重新加载后先同步清单，让这次检查也能看到变化。
            EditorApplication.delayCall += SyncAfterScriptReload;
            // AA 全量和内容更新的 Packed Mode 都在计算资源依赖前调用此回调。
            var previous = ContentPipeline.BuildCallbacks.PostScriptsCallbacks;
            ContentPipeline.BuildCallbacks.PostScriptsCallbacks = (parameters, results) =>
            {
                var result = previous?.Invoke(parameters, results) ?? ReturnCode.Success;
                if ((int)result >= 0 && parameters is AddressableAssetsBundleBuildParameters &&
                    FrameworkClassCollectorSettings.instance.HasHotFolder)
                {
                    FrameworkClassCollectorSettings.instance.CollectSaved(canAddEntries: false);
                }
                return result;
            };
        }

        private static void SyncAfterScriptReload()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !FrameworkClassCollectorSettings.instance.HasHotFolder) return;
            try
            {
                FrameworkClassCollectorSettings.instance.CollectSaved(canAddEntries: true);
            }
            catch (Exception e)
            {
                Debug.LogError($"同步框架子类清单失败：{e.Message}");
            }
        }

        private static void CheckBeforePlay(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingEditMode) return;

            var error = GetValidationError();
            if (error != null) Debug.LogError(error);
        }

        // AddressablesPlayerBuildProcessor 的顺序为 1，先同步清单，再让 AA 准备 Player 资源。
        public override int callbackOrder => 0;

        /// <summary>先生成当前构建目标的清单，再交给 Player 和 Addressables 使用。</summary>
        public override void PrepareForBuild(BuildPlayerContext buildPlayerContext)
        {
            FrameworkClassCollectorSettings.instance.CollectSaved(canAddEntries: true);
        }

        private static string GetValidationError()
        {
            var errors = new List<string>();
            try
            {
                foreach (var list in CollectClassLists())
                {
                    var differences = new List<string>();
                    try
                    {
                        var saved = ClassDataUtility.LoadJson(list.Key);
                        if (saved == null) continue;
                        CompareNames(list.Value, saved, differences);
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException)
                    {
                        differences.Add(e.Message);
                    }
                    if (differences.Count > 0)
                        errors.Add($"{list.Key}.json\n{string.Join("\n", differences)}");
                }
            }
            catch (Exception e)
            {
                errors.Add(e.Message);
            }

            return errors.Count == 0 ? null
                : $"框架子类清单校对失败，请重新运行「{ClassDataUtility.Menu}」。\n{string.Join("\n", errors)}";
        }

        private static Dictionary<string, List<string>> CollectClassLists(HashSet<Type> preserved = null)
        {
            // 菜单、Play 校验和构建前校验使用同一组模块及当前目标平台的程序集。
            var assemblies = CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies);
            var playerNames = new HashSet<string>(assemblies.Select(a => a.name));
            playerNames.UnionWith(assemblies.SelectMany(a => a.compiledAssemblyReferences)
                .Select(path => Path.GetFileNameWithoutExtension(path)));

            var lists = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var module in _modules)
            {
                var file = module.FileName;
                if (string.IsNullOrWhiteSpace(file) || file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    file.Contains('\\') || file.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"清单名“{file}”无效，请填写不带目录和 .json 后缀的文件名。");
                }
                if (lists.ContainsKey(file))
                {
                    throw new InvalidDataException($"清单名“{file}”重复，请检查 FrameworkClassCollector.Modules.cs。");
                }

                // 仅收集可在 Player 中使用的具体子类，跳过抽象类和未封闭的泛型。
                var types = TypeCache.GetTypesDerivedFrom(module.BaseType)
                    .Where(t => !t.IsAbstract && !t.ContainsGenericParameters && playerNames.Contains(t.Assembly.GetName().Name))
                    .ToList();
                preserved?.UnionWith(types);
                lists.Add(file, types.Select(ClassDataUtility.GetTypeName).OrderBy(name => name, StringComparer.Ordinal).ToList());
            }
            return lists;
        }

        /// <summary>忽略排列顺序，检查清单中缺少、多余或重复的类型名称。</summary>
        private static void CompareNames(List<string> expected, JToken saved, List<string> differences)
        {
            if (!(saved is JArray names) || names.Any(item => item.Type != JTokenType.String))
            {
                differences.Add("清单必须是类型名称字符串数组。");
                return;
            }

            var missing = new HashSet<string>(expected, StringComparer.Ordinal);
            foreach (var name in names.Values<string>())
            {
                if (!missing.Remove(name))
                {
                    differences.Add($"多余或重复的类：{name}");
                }
            }
            foreach (var name in missing.OrderBy(n => n, StringComparer.Ordinal))
            {
                differences.Add($"缺少类：{name}");
            }
        }

        private static string LinkXml(IEnumerable<Type> types)
        {
            var root = new XElement("linker");
            foreach (var group in types.GroupBy(t => t.Assembly.GetName().Name).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var assembly = new XElement("assembly", new XAttribute("fullname", group.Key));
                foreach (var type in group.OrderBy(t => t.FullName, StringComparer.Ordinal))
                    assembly.Add(new XElement("type", new XAttribute("fullname", type.FullName.Replace('+', '/')),
                        new XAttribute("preserve", "all")));
                root.Add(assembly);
            }
            return root.ToString();
        }

        private static ICollection<string> WriteFiles(Dictionary<string, string> files)
        {
            var previous = new Dictionary<string, byte[]>();
            try
            {
                foreach (var file in files)
                {
                    if (File.Exists(file.Key) && File.ReadAllText(file.Key) == file.Value) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(file.Key));
                    previous.Add(file.Key, File.Exists(file.Key) ? File.ReadAllBytes(file.Key) : null);
                    File.WriteAllText(file.Key, file.Value);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                foreach (var file in previous)
                {
                    if (file.Value == null) File.Delete(file.Key);
                    else if (!File.Exists(file.Key) || !file.Value.SequenceEqual(File.ReadAllBytes(file.Key)))
                        File.WriteAllBytes(file.Key, file.Value);
                }
                throw;
            }
            return previous.Keys;
        }
    }
}
