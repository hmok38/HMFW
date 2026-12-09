using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using HMFW.Core;
using HMFW.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build;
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

        /// <summary>窗口保存时，生成当前目标的母包清单、裁剪配置和可选的热更副本。</summary>
        internal static void Collect(string folder)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException(EditModeRequiredMessage);
            }

            var preserved = new HashSet<Type>();
            var files = new Dictionary<string, string>();
            var lists = CollectClassLists(preserved);
            foreach (var pair in lists)
            {
                var json = JsonConvert.SerializeObject(pair.Value, Formatting.Indented);
                files.Add($"{ResourcesFolder}/{pair.Key}.json", json);
                if (folder.Length > 0)
                {
                    files.Add($"{folder}/{pair.Key}.json", json);
                }
            }
            files.Add($"{Output}/link.xml", LinkXml(preserved));
            // 所有清单准备好后再落盘，只有 Assets 下的输出需要导入 Unity。
            var changedAssets = WriteFiles(files)
                .Where(path => path.StartsWith("Assets/", StringComparison.Ordinal)).ToList();
            if (changedAssets.Any(path => !AssetDatabase.IsValidFolder(Path.GetDirectoryName(path).Replace('\\', '/'))))
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                return;
            }
            foreach (var path in changedAssets)
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
        }

        [InitializeOnLoadMethod]
        private static void RegisterPlayModeCheck()
        {
            EditorApplication.playModeStateChanged += CheckBeforePlay;
        }

        private static void CheckBeforePlay(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingEditMode) return;

            var error = GetValidationError();
            if (error != null)
            {
                Debug.LogError(error);
            }
        }

        /// <summary>构建 Player 前核对已保存的清单，发现差异时中止构建。</summary>
        public override void PrepareForBuild(BuildPlayerContext buildPlayerContext)
        {
            var error = GetValidationError();
            if (error != null)
            {
                throw new BuildFailedException(error);
            }
        }

        private static string GetValidationError()
        {
            var errors = new List<string>();
            try
            {
                // 每次只扫描一次，用同一份结果核对母包和配置的热更副本。
                var hotFolder = FrameworkClassCollectorSettings.instance.HotFolder;
                foreach (var list in CollectClassLists())
                {
                    CheckFile($"{ResourcesFolder}/{list.Key}.json", list.Value, errors);
                    if (!string.IsNullOrEmpty(hotFolder))
                    {
                        CheckFile($"{hotFolder}/{list.Key}.json", list.Value, errors);
                    }
                }
            }
            catch (Exception e)
            {
                errors.Add(e.Message);
            }

            return errors.Count == 0 ? null
                : $"框架子类清单校验失败，请打开「{ClassDataUtility.Menu}」并点击「保存并收集」。\n{string.Join("\n", errors)}";
        }

        private static void CheckFile(string path, List<string> expected, List<string> errors)
        {
            if (!File.Exists(path))
            {
                errors.Add($"缺少清单文件：{path}");
                return;
            }
            try
            {
                var differences = new List<string>();
                CompareNames(expected, JToken.Parse(File.ReadAllText(path)), differences);
                if (differences.Count > 0)
                {
                    errors.Add($"{path}\n{string.Join("\n", differences)}");
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException)
            {
                errors.Add($"{path}\n{e.Message}");
            }
        }

        private static Dictionary<string, List<string>> CollectClassLists(HashSet<Type> preserved = null)
        {
            // 窗口生成、进入 Play 和构建 Player 的校验使用相同的模块、程序集和筛选条件。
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
                if (module.BaseType == typeof(UIBase))
                {
                    CheckUINames(types);
                }
                else if (module.BaseType == typeof(GameStateBase))
                {
                    CheckGameStateNames(types);
                }
                else if (module.BaseType == typeof(FsmState<>))
                {
                    CheckFsmStateNames(types);
                }
                preserved?.UnionWith(types);
                lists.Add(file, types.Select(ClassDataUtility.GetTypeName).OrderBy(name => name, StringComparer.Ordinal).ToList());
            }
            return lists;
        }

        /// <summary>检查按名称打开 UI 时，每个完整类名或别名都只指向一个界面。</summary>
        private static void CheckUINames(List<Type> types)
        {
            var owners = new Dictionary<string, Type>(StringComparer.Ordinal);
            foreach (var type in types)
            {
                CheckName(type.FullName, type);
                var attribute = (UIAttribute)Attribute.GetCustomAttribute(type, typeof(UIAttribute));
                if (!string.IsNullOrWhiteSpace(attribute?.UIAlias))
                {
                    CheckName(attribute.UIAlias, type);
                }
            }

            void CheckName(string name, Type owner)
            {
                // 同一个界面可以用自己的完整类名作为别名。
                if (owners.TryGetValue(name, out var previous) && previous != owner)
                {
                    throw new InvalidDataException(
                        $"UI 名称“{name}”重复：{ClassDataUtility.GetTypeName(previous)} 与 {ClassDataUtility.GetTypeName(owner)}。" +
                        "请修改冲突的完整类名或 UIAlias 后重新收集。");
                }
                owners[name] = owner;
            }
        }

        /// <summary>GameFsmMgr 按短名查找游戏状态，重名时列出完整类名和程序集。</summary>
        private static void CheckGameStateNames(List<Type> states)
        {
            var conflict = states.GroupBy(state => state.Name, StringComparer.Ordinal)
                .FirstOrDefault(group => group.Count() > 1);
            if (conflict == null)
            {
                return;
            }

            var names = conflict.Select(ClassDataUtility.GetTypeName).OrderBy(name => name, StringComparer.Ordinal);
            throw new InvalidDataException(
                $"游戏状态短名“{conflict.Key}”重复，请修改重名的状态类后重新收集。\n{string.Join("\n", names)}");
        }

        /// <summary>检查同一宿主下的状态短名，冲突时列出宿主和各状态所属的程序集。</summary>
        private static void CheckFsmStateNames(List<Type> states)
        {
            foreach (var group in states.GroupBy(state => (Host: GetFsmHost(state), ShortName: state.Name)))
            {
                if (group.Count() < 2)
                {
                    continue;
                }

                var conflicts = group.Select(ClassDataUtility.GetTypeName).OrderBy(name => name, StringComparer.Ordinal);
                throw new InvalidDataException(
                    $"宿主 {ClassDataUtility.GetTypeName(group.Key.Host)} 下的 FSM 状态短名“{group.Key.ShortName}”重复。" +
                    $"请修改重名的状态类后重新收集。\n{string.Join("\n", conflicts)}");
            }
        }

        private static Type GetFsmHost(Type state)
        {
            // 宿主是 FsmState<T> 的 T，间接继承的状态也沿基类查找。
            for (var parent = state.BaseType; parent != null; parent = parent.BaseType)
            {
                if (parent.IsGenericType && parent.GetGenericTypeDefinition() == typeof(FsmState<>))
                {
                    return parent.GetGenericArguments()[0];
                }
            }
            throw new InvalidDataException($"无法确定 FSM 状态 {ClassDataUtility.GetTypeName(state)} 的宿主。");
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
