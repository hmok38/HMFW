using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Presets;
using UnityEngine;

namespace HM.HMFW.Editor
{
    /// <summary>保存自定义纹理导入开关和预设规则，校验路径并按目录整理规则。</summary>
    internal sealed class CustomTextureImportConfig : ScriptableObject
    {
        private const string EDITOR_FOLDER = "Assets/Editor";
        private const string CONFIG_FOLDER = EDITOR_FOLDER + "/HMFW";
        internal const string ASSET_PATH = CONFIG_FOLDER + "/CustomTextureImportConfig.asset";

        [Tooltip("启用后自动处理首次导入且未携带 .meta 的纹理，并允许手动检查已有纹理。")]
        [SerializeField] private bool _enabled;

        [Tooltip("每组路径共用一份纹理预设。文件路径优先，目录包含子目录。")]
        [SerializeField] private List<TextureImportRule> _groups = new();

        internal bool Enabled => _enabled;

        internal IEnumerable<Preset> Presets => _groups.Select(group => group.Preset);

        internal IEnumerable<string> Paths => _groups.SelectMany(group => group.Paths).Select(NormalizePath);

        internal static bool IsConfigPath(string path)
        {
            return string.Equals(path, ASSET_PATH, StringComparison.OrdinalIgnoreCase);
        }

        internal static CustomTextureImportConfig Load()
        {
            return AssetDatabase.LoadAssetAtPath<CustomTextureImportConfig>(ASSET_PATH);
        }

        internal static CustomTextureImportConfig Create()
        {
            // CreateAsset 会覆盖同名文件，先保护占用固定路径的其他资源和暂未导入的文件。
            if (File.Exists(ASSET_PATH) || Directory.Exists(ASSET_PATH) || Load() != null)
            {
                throw new IOException($"配置表路径已被占用，请检查 {ASSET_PATH}。");
            }

            EnsureFolder("Assets", "Editor");
            EnsureFolder(EDITOR_FOLDER, "HMFW");
            var config = CreateInstance<CustomTextureImportConfig>();
            try
            {
                AssetDatabase.CreateAsset(config, ASSET_PATH);
                if (Load() != config)
                {
                    throw new IOException($"未能在 {ASSET_PATH} 创建配置表。");
                }

                return config;
            }
            finally
            {
                if (!EditorUtility.IsPersistent(config))
                {
                    DestroyImmediate(config);
                }
            }
        }

        internal bool HasValidRules(List<string> errors)
        {
            return GetRules(errors).Values.Any(rules => rules.Any(rule => rule.Preset != null));
        }

        /// <summary>按所在目录归集规则。文件名为空表示递归目录规则，预设为空表示该规则无效或冲突。</summary>
        internal Dictionary<string, List<(int Group, string Pattern, Preset Preset)>> GetRules(
            List<string> errors = null)
        {
            var result = new Dictionary<string, List<(int Group, string Pattern, Preset Preset)>>(
                StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _groups.Count; i++)
            {
                seen.Clear();
                var group = _groups[i];
                var preset = group.Preset;
                if (!IsTexturePreset(preset))
                {
                    errors?.Add($"配置组 {i} 需要有效的 TextureImporter 预设。");
                    preset = null;
                }

                if (group.Paths.Count == 0)
                {
                    errors?.Add($"配置组 {i} 请至少添加一条路径。");
                }

                foreach (string value in group.Paths)
                {
                    if (!TryParsePath(value, out string directory, out string pattern))
                    {
                        errors?.Add($"配置组 {i} 的路径无效。请填写 Assets 下的已有目录或完整文件路径，通配符仅用于文件名。\n{value}");
                        continue;
                    }

                    string path = pattern == null ? directory : directory + "/" + pattern;
                    if (!seen.Add(path))
                    {
                        errors?.Add($"配置组 {i} 重复指定了 {path}，只使用一次。");
                        continue;
                    }

                    if (!result.TryGetValue(directory, out var rules))
                    {
                        rules = new List<(int, string, Preset)>();
                        result.Add(directory, rules);
                    }

                    // 同一目录允许同时配置通用预设和文件规则。不同通配符是否重叠要等实际文件名确定。
                    int index = rules.FindIndex(rule => string.Equals(rule.Pattern, pattern,
                        StringComparison.OrdinalIgnoreCase));
                    if (index >= 0)
                    {
                        int owner = rules[index].Group;
                        rules[index] = (owner, pattern, null);
                        errors?.Add($"配置组 {owner} 和 {i} 的规则冲突，已跳过 {path}。");
                        continue;
                    }

                    rules.Add((i, pattern, preset));
                }
            }

            return result;
        }

        /// <summary>先识别已有目录，包括名字带点的目录。文件名可包含通配符，也可在纹理导入前填写。</summary>
        internal static bool TryParsePath(string value, out string directory, out string pattern)
        {
            string path = NormalizePath(value);
            directory = path;
            pattern = null;
            bool wildcard = HasWildcards(path);
            if (!wildcard && IsValidDirectory(path))
            {
                return true;
            }

            directory = ParentDirectory(path);
            if (HasWildcards(directory) || !IsValidDirectory(directory))
            {
                return false;
            }

            string input = value.TrimEnd();
            if (input.EndsWith("/", StringComparison.Ordinal) || input.EndsWith("\\", StringComparison.Ordinal))
            {
                return false;
            }

            pattern = path.Substring(directory.Length + 1);
            if (wildcard)
            {
                return true;
            }

            // 已存在的文件按导入器判断，尚未导入的文件保留完整文件名，供首次导入时匹配。
            return File.Exists(path)
                ? AssetDatabase.GetImporterType(path) == typeof(TextureImporter)
                : Path.HasExtension(pattern);
        }

        internal static bool HasWildcards(string path)
        {
            return path.IndexOf('*') >= 0 || path.IndexOf('?') >= 0;
        }

        internal static string ParentDirectory(string path)
        {
            int separator = path.LastIndexOf('/');
            return separator < 0 ? string.Empty : path.Substring(0, separator);
        }

        internal static string NormalizePath(string path)
        {
            string normalized = (path ?? string.Empty).Trim().Replace('\\', '/').TrimEnd('/');
            while (normalized.Contains("//"))
            {
                normalized = normalized.Replace("//", "/");
            }

            return normalized;
        }

        internal static bool IsTexturePreset(Preset preset)
        {
            return preset != null && preset.IsValid() &&
                preset.GetTargetFullTypeName() == typeof(TextureImporter).FullName;
        }

        /// <summary>从给定路径逐级回到根目录，保证 UI 和 UI2 不会互相匹配。</summary>
        internal static IEnumerable<string> PathAndParents(string path)
        {
            while (!string.IsNullOrEmpty(path))
            {
                yield return path;
                path = ParentDirectory(path);
            }
        }

        private static bool IsValidDirectory(string path)
        {
            return (path.Equals("Assets", StringComparison.OrdinalIgnoreCase) ||
                    path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)) &&
                !path.Contains("/../") && !path.Contains("/./") &&
                !path.EndsWith("/..", StringComparison.Ordinal) && !path.EndsWith("/.", StringComparison.Ordinal) &&
                AssetDatabase.IsValidFolder(path);
        }

        private static void EnsureFolder(string parent, string name)
        {
            string path = parent + "/" + name;
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            if (File.Exists(path) || Directory.Exists(path) ||
                string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, name)) || !AssetDatabase.IsValidFolder(path))
            {
                throw new IOException($"无法创建目录 {path}，请检查路径是否被占用或只读。");
            }
        }

        /// <summary>标记需要在原生列表中显示定位按钮的路径。</summary>
        internal sealed class TexturePathAttribute : PropertyAttribute
        {
        }

        /// <summary>将一份纹理导入预设关联到目录、完整文件路径或带通配符的文件路径。</summary>
        [Serializable]
        private sealed class TextureImportRule
        {
            [Tooltip("选择从 TextureImporter 创建的预设，只会应用预设包含的属性。")]
            [SerializeField] private Preset _preset;

            [Tooltip("可混合填写目录、纹理文件和通配符路径，例如 Assets/UI、Assets/UI/Gold.png、Assets/UI/Icon_*.png。")]
            [SerializeField, TexturePath] private List<string> _paths = new();

            internal Preset Preset => _preset;

            internal IReadOnlyList<string> Paths => _paths;
        }
    }
}
