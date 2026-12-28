using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using UnityEditor;
using UnityEditor.Presets;
using UnityEngine;
using PropertyMap = System.Collections.Generic.Dictionary<string, UnityEditor.PropertyModification>;

namespace HM.HMFW.Editor
{
    /// <summary>为自动导入和手动检查匹配纹理预设并比较导入设置。仅手动检查记录不符或检查失败的纹理。</summary>
    internal sealed class CustomTextureImportChecker
    {
        private const string PLATFORM_SIZE = "m_PlatformSettings.Array.size";
        private const string PLATFORM_PREFIX = "m_PlatformSettings.Array.data[";
        private const string TARGET = ".m_BuildTarget";
        private const string OVERRIDE = ".m_Overridden";
        private const string DEFAULT_PLATFORM = "DefaultTexturePlatform";

        private readonly Dictionary<string, List<(int Group, string Pattern, Preset Preset)>> _rules;
        private readonly Dictionary<Preset, Dictionary<string, (string Prefix, PropertyMap Fields)>> _settings = new();
        private readonly PropertyMap _actual = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _platforms = new(StringComparer.Ordinal);
        // 保留检查时的 GUID，避免用户点击设置时原路径已被另一张纹理占用。
        private readonly Dictionary<Preset, List<(string Path, string Guid)>> _mismatches = new();
        private readonly Dictionary<string, string> _failures = new(StringComparer.OrdinalIgnoreCase);
        private Dictionary<Preset, int> _presetRevisions;
        private HashSet<string> _dependencies;

        internal int Count => MatchedCount + MismatchCount + _failures.Count;

        internal int MatchedCount { get; private set; }

        internal int MismatchCount { get; private set; }

        internal IReadOnlyDictionary<Preset, List<(string Path, string Guid)>> Mismatches => _mismatches;

        internal IReadOnlyDictionary<string, string> Failures => _failures;

        internal CustomTextureImportChecker(CustomTextureImportConfig config)
        {
            _rules = config.GetRules();
        }

        internal static CustomTextureImportChecker Check(CustomTextureImportConfig config)
        {
            if (!config.Enabled)
            {
                return null;
            }

            var result = new CustomTextureImportChecker(config);
            if (!result._rules.Values.Any(rules => rules.Any(rule => rule.Preset != null)))
            {
                return null;
            }

            const string TITLE = "检查纹理导入设置";
            try
            {
                EditorUtility.DisplayProgressBar(TITLE, "正在按文件路径和目录收集纹理…", 0f);
                string[] guids = result.GetSearchGuids();
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (i % 32 == 0 && EditorUtility.DisplayCancelableProgressBar(TITLE, path, (float)i / guids.Length))
                    {
                        return null;
                    }

                    result.CheckTexture(path, guids[i]);
                }

                // 记住检查时的路径。即使预设已被删除或失效目录重新出现，窗口也能识别这次变更。
                result._presetRevisions = config.Presets.Where(p => p != null).Distinct()
                    .ToDictionary(p => p, p => EditorUtility.GetDirtyCount(p));
                var paths = result._presetRevisions.Keys.Select(p => AssetDatabase.GetAssetPath(p));
                result._dependencies = config.Paths.Concat(paths).Append(CustomTextureImportConfig.ASSET_PATH)
                    .SelectMany(CustomTextureImportConfig.PathAndParents).ToHashSet(StringComparer.OrdinalIgnoreCase);
                return result;
            }
            finally
            {
                // 窗口展示结果时无需继续保留本次比较用的预设属性。
                result._settings.Clear();
                EditorUtility.ClearProgressBar();
            }
        }

        internal bool HasChangedPresets()
        {
            foreach (var pair in _presetRevisions)
            {
                if (pair.Key == null || EditorUtility.GetDirtyCount(pair.Key) != pair.Value)
                {
                    return true;
                }
            }

            return false;
        }

        internal bool IsAffectedBy(string path, bool movedOrDeleted)
        {
            // 移动的可能是整棵目录，已移走的资源也无法再按原路径查询导入器。
            return _dependencies.Contains(path) || IsInScope(path) &&
                (movedOrDeleted || AssetDatabase.GetImporterType(path) == typeof(TextureImporter));
        }

        private bool IsInScope(string path)
        {
            // 多条文件规则同时命中的纹理也要进入检查，以便显示冲突并在资源变化后刷新结果。
            return Match(path, out string conflict) != null || conflict != null;
        }

        private void CheckTexture(string path, string guid)
        {
            try
            {
                // 文件可能在收集后被移走，或仍被 Unity 的资源数据库记录。缺失文件不计入统计。
                var preset = Match(path, out string conflict);
                if ((preset == null && conflict == null) || !File.Exists(path) ||
                    AssetDatabase.GetImporterType(path) != typeof(TextureImporter))
                {
                    return;
                }

                if (conflict != null)
                {
                    _failures[path] = conflict;
                    return;
                }

                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (MatchesSettings(preset, importer))
                {
                    MatchedCount++;
                }
                else
                {
                    AddMismatch(preset, path, guid);
                }
            }
            catch (Exception exception) when (exception is not ExitGUIException)
            {
                // 记录当前纹理的失败原因，继续检查其余纹理。
                _failures[path] = exception.Message;
            }
        }

        internal Preset Match(string assetPath, out string conflict)
        {
            conflict = null;
            string path = CustomTextureImportConfig.NormalizePath(assetPath);
            string directory = CustomTextureImportConfig.ParentDirectory(path);
            string name = Path.GetFileName(path);
            foreach (string parent in CustomTextureImportConfig.PathAndParents(directory))
            {
                if (!_rules.TryGetValue(parent, out var rules))
                {
                    continue;
                }

                // 文件名只在路径指定的这一层匹配。向上查找时，只考虑递归目录规则。
                int fallback = -1;
                int match = -1;
                for (int i = 0; i < rules.Count; i++)
                {
                    var rule = rules[i];
                    if (rule.Pattern == null)
                    {
                        fallback = i;
                        continue;
                    }

                    if (parent != directory || !MatchesFileName(rule.Pattern, name))
                    {
                        continue;
                    }

                    if (match >= 0)
                    {
                        var first = rules[match];
                        conflict = $"配置组 {first.Group} 的 {first.Pattern} 和配置组 {rule.Group} 的 {rule.Pattern} " +
                            "同时匹配，已跳过该纹理。";
                        return null;
                    }

                    match = i;
                }

                // 已命中但预设失效或规则冲突时也要停止，不能改用其他目录的预设。
                int selected = match >= 0 ? match : fallback;
                if (selected >= 0)
                {
                    return rules[selected].Preset;
                }
            }

            return null;
        }

        /// <summary>定位只看当前这一条路径，按文件名排序后取第一张已导入的纹理。</summary>
        internal static string FindFirstTexture(string path)
        {
            if (!CustomTextureImportConfig.TryParsePath(path, out string directory, out string pattern) ||
                pattern == null)
            {
                return null;
            }

            return GetMatchingFiles(directory, pattern)
                .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
                .ThenBy(file => file, StringComparer.Ordinal)
                .FirstOrDefault(file => AssetDatabase.GetImporterType(file) == typeof(TextureImporter));
        }

        private static bool MatchesFileName(string pattern, string name)
        {
            return FileSystemName.MatchesSimpleExpression(pattern, name, ignoreCase: true);
        }

        internal bool MatchesSettings(Preset preset, TextureImporter importer, bool forImport = false)
        {
            if (importer == null || !preset.CanBeAppliedTo(importer))
            {
                string reason = importer == null ? "无法读取纹理导入器。" : $"无法将预设 {preset.name} 用于此纹理。";
                throw new InvalidOperationException(reason);
            }

            // 一批纹理只读取一次目标预设，全部排除时无需创建导入器快照。
            if (!_settings.TryGetValue(preset, out var expected))
            {
                expected = ReadSettings(preset);
                _settings.Add(preset, expected);
            }

            if (expected.Count == 0)
            {
                return true;
            }

            // 每张纹理只保留比较期间的值，下一张复用字典。检查时不修改原导入器。
            var snapshot = new Preset(importer);
            try
            {
                bool comparePlatforms = expected.Count > 1 || !expected.TryGetValue(string.Empty, out var common) ||
                    common.Fields.ContainsKey(PLATFORM_SIZE);
                foreach (var property in snapshot.PropertyModifications)
                {
                    string path = property.propertyPath;
                    if (path.StartsWith(PLATFORM_PREFIX, StringComparison.Ordinal))
                    {
                        if (!comparePlatforms)
                        {
                            continue;
                        }

                        if (path.EndsWith(TARGET, StringComparison.Ordinal))
                        {
                            _platforms.Add(property.value, path.Substring(0, path.Length - TARGET.Length));
                        }
                    }

                    _actual[path] = property;
                }

                bool matches = CompareProperties(expected);
                if (!matches && forImport)
                {
                    // 排除了平台名时，原生 ApplyTo 可能按数组位置写入。位置不一致时不冒险改动其他平台。
                    foreach (var group in expected)
                    {
                        var (prefix, fields) = group.Value;
                        if (prefix.Length > 0 && !fields.ContainsKey(prefix + TARGET) &&
                            (!_platforms.TryGetValue(group.Key, out string actual) || actual != prefix))
                        {
                            throw new InvalidOperationException($"预设 {preset.name} 排除了 {group.Key} 的名称，" +
                                "且对应的平台位置不一致，已停止写入。");
                        }
                    }
                }

                return matches;
            }
            finally
            {
                _actual.Clear();
                _platforms.Clear();
                UnityEngine.Object.DestroyImmediate(snapshot);
            }
        }

        private string[] GetSearchGuids()
        {
            // 仅目录规则需要递归搜索，空数组传给 FindAssets 会扩大到整个工程。
            var directories = _rules.Where(pair => pair.Value.Any(rule => rule.Pattern == null && rule.Preset != null))
                .Select(pair => pair.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var roots = directories.Where(directory =>
                !CustomTextureImportConfig.PathAndParents(directory).Skip(1).Any(directories.Contains)).ToArray();
            var guids = new HashSet<string>(StringComparer.Ordinal);
            if (roots.Length > 0)
            {
                guids.UnionWith(AssetDatabase.FindAssets(string.Empty, roots));
            }

            foreach (var pair in _rules)
            {
                if (CustomTextureImportConfig.PathAndParents(pair.Key).Any(directories.Contains))
                {
                    continue;
                }

                // 文件路径可以单独使用。精确路径直接查 GUID，通配符只枚举所在目录一层。
                var patterns = pair.Value.Where(rule => rule.Pattern != null && rule.Preset != null)
                    .Select(rule => rule.Pattern).ToArray();
                if (!patterns.Any(CustomTextureImportConfig.HasWildcards))
                {
                    foreach (string pattern in patterns)
                    {
                        AddFile(pair.Key + "/" + pattern);
                    }

                    continue;
                }

                foreach (string file in GetMatchingFiles(pair.Key, patterns))
                {
                    AddFile(file);
                }
            }

            return guids.ToArray();

            void AddFile(string path)
            {
                string guid = AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets);
                if (!string.IsNullOrEmpty(guid))
                {
                    guids.Add(guid);
                }
            }
        }

        /// <summary>手动检查和定位共用同一层目录的文件名匹配，不把子目录或 .meta 文件当成候选资源。</summary>
        private static IEnumerable<string> GetMatchingFiles(string directory, params string[] patterns)
        {
            // 使用资源数据库记录的目录大小写，避免在区分大小写的文件系统上找错目录。
            string id = AssetDatabase.AssetPathToGUID(directory, AssetPathToGUIDOptions.OnlyExistingAssets);
            string folder = string.IsNullOrEmpty(id) ? null : AssetDatabase.GUIDToAssetPath(id);
            string[] files;
            try
            {
                files = Directory.GetFiles(string.IsNullOrEmpty(folder) ? directory : folder);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Debug.LogWarning($"无法读取纹理目录 {directory}，已跳过该目录。\n{exception.Message}");
                return Array.Empty<string>();
            }

            return files.Where(file => !file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) &&
                patterns.Any(pattern => MatchesFileName(pattern, Path.GetFileName(file))))
                .Select(CustomTextureImportConfig.NormalizePath);
        }

        private static Dictionary<string, (string Prefix, PropertyMap Fields)> ReadSettings(Preset preset)
        {
            // 普通属性放在空名称下。平台属性按名称分组，避免对每张纹理重新拆分全部路径。
            var settings = new Dictionary<string, (string Prefix, PropertyMap Fields)>(StringComparer.Ordinal);
            var groups = preset.PropertyModifications.GroupBy(property =>
            {
                string path = property.propertyPath;
                return path.StartsWith(PLATFORM_PREFIX, StringComparison.Ordinal)
                    ? path.Substring(0, path.IndexOf(']', PLATFORM_PREFIX.Length) + 1)
                    : string.Empty;
            });

            PropertyModification[] all = null;
            foreach (var group in groups)
            {
                string prefix = group.Key;
                var fields = group.ToDictionary(property => property.propertyPath, StringComparer.Ordinal);
                if (prefix.Length == 0)
                {
                    settings.Add(string.Empty, (prefix, fields));
                    continue;
                }

                string key = prefix + TARGET;
                if (!fields.TryGetValue(key, out var target))
                {
                    // 只从副本读取被排除的平台名，排除的字段不会加入比较。
                    all ??= ReadAllProperties(preset);
                    target = Array.Find(all, item => item.propertyPath == key);
                }

                if (string.IsNullOrEmpty(target?.value) || settings.ContainsKey(target.value))
                {
                    throw new InvalidOperationException($"无法确定预设 {preset.name} 中 {prefix} 对应的唯一平台。");
                }

                settings.Add(target.value, (prefix, fields));
            }

            // 只有完整的平台列表才检查额外的覆盖。普通属性占一组，不计入平台数量。
            if (settings.TryGetValue(string.Empty, out var common) &&
                common.Fields.TryGetValue(PLATFORM_SIZE, out var size) &&
                (all != null || !int.TryParse(size.value, out int count) || count != settings.Count - 1))
            {
                common.Fields.Remove(PLATFORM_SIZE);
            }

            return settings;
        }

        private static PropertyModification[] ReadAllProperties(Preset preset)
        {
            var copy = UnityEngine.Object.Instantiate(preset);
            try
            {
                copy.excludedProperties = Array.Empty<string>();
                return copy.PropertyModifications;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(copy);
            }
        }

        private bool CompareProperties(Dictionary<string, (string Prefix, PropertyMap Fields)> settings)
        {
            foreach (var group in settings)
            {
                string platform = group.Key;
                var (prefix, fields) = group.Value;
                string actualPrefix = prefix;
                if (platform.Length > 0)
                {
                    // 同一平台在两个数组中的位置可以不同，始终按平台名查找。
                    bool exists = _platforms.TryGetValue(platform, out actualPrefix);
                    if (platform != DEFAULT_PLATFORM && fields.TryGetValue(prefix + OVERRIDE, out var flag) &&
                        flag.value == "0")
                    {
                        // 关闭覆盖时继承默认设置，未启用的旧参数不参与比较。
                        if (exists && IsOverridden(actualPrefix))
                        {
                            return false;
                        }

                        continue;
                    }

                    if (!exists)
                    {
                        return false;
                    }
                }

                foreach (var property in fields.Values)
                {
                    string path = property.propertyPath;
                    if (path == PLATFORM_SIZE)
                    {
                        // Unity 可能补充未启用覆盖的平台，不能直接比较数组长度。
                        if (_platforms.Any(pair => !settings.ContainsKey(pair.Key) && IsOverridden(pair.Value)))
                        {
                            return false;
                        }

                        continue;
                    }

                    if (prefix != actualPrefix)
                    {
                        path = actualPrefix + path.Substring(prefix.Length);
                    }

                    if (!_actual.TryGetValue(path, out var value) || value.value != property.value ||
                        value.objectReference != property.objectReference)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private bool IsOverridden(string prefix)
        {
            return _actual.TryGetValue(prefix + OVERRIDE, out var flag) && flag.value == "1";
        }

        private void AddMismatch(Preset preset, string path, string guid)
        {
            if (!_mismatches.TryGetValue(preset, out var textures))
            {
                textures = new List<(string, string)>();
                _mismatches.Add(preset, textures);
            }

            textures.Add((path, guid));
            MismatchCount++;
        }
    }
}
