using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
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

        [MenuItem(ClassDataUtility.Menu)]
        private static void Collect()
        {
            try
            {
                var preserved = new HashSet<Type>();
                var lists = CollectClassLists(preserved);
                var files = lists.ToDictionary(
                    pair => $"{ResourcesFolder}/{pair.Key}.json",
                    pair => JsonConvert.SerializeObject(pair.Value, Formatting.Indented));
                files.Add($"{Output}/link.xml", LinkXml(preserved));
                WriteFiles(files);
                AssetDatabase.Refresh();
                FW.EditorClassDataEvents.Invalidate();
                var counts = lists.Select(pair => $"{pair.Key} 共 {pair.Value.Count} 个类");
                Debug.Log($"已收集框架子类，{string.Join("，", counts)}，保存到 {ResourcesFolder}。");
            }
            catch (Exception e)
            {
                Debug.LogError($"收集框架子类失败：{e.Message}");
            }
        }

        [InitializeOnLoadMethod]
        private static void RegisterPlayModeCheck()
        {
            EditorApplication.playModeStateChanged += CheckOnPlay;
        }

        private static void CheckOnPlay(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;

            var error = GetValidationError(ClassDataUtility.LoadJson);
            if (error != null) Debug.LogError(error);
        }

        /// <summary>构建前校验磁盘上的子类清单，有差异时停止构建。</summary>
        public override void PrepareForBuild(BuildPlayerContext buildPlayerContext)
        {
            var error = GetValidationError(ReadGeneratedFile);
            if (error != null) throw new BuildFailedException(error);
        }

        private static JToken ReadGeneratedFile(string name)
        {
            var path = $"{ResourcesFolder}/{name}.json";
            if (!File.Exists(path)) throw new FileNotFoundException($"缺少清单文件 {path}。", path);

            return JToken.Parse(File.ReadAllText(path));
        }

        private static string GetValidationError(Func<string, JToken> loadFile)
        {
            var errors = new List<string>();
            try
            {
                foreach (var list in CollectClassLists())
                {
                    var differences = new List<string>();
                    try
                    {
                        var saved = loadFile(list.Key);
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

        private static void WriteFiles(Dictionary<string, string> files)
        {
            Directory.CreateDirectory(ResourcesFolder);
            var previous = new Dictionary<string, byte[]>();
            try
            {
                foreach (var file in files)
                {
                    if (File.Exists(file.Key) && File.ReadAllText(file.Key) == file.Value) continue;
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
        }
    }
}
