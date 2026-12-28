using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.Presets;
using UnityEngine;

namespace HM.HMFW.Editor
{
    /// <summary>等 Unity 和 Spine 处理完新纹理后应用预设，也为检查列表选中的纹理写入导入设置。</summary>
    internal sealed class CustomTextureImportPostprocessor : AssetPostprocessor
    {
        private const string RELOAD_KEY = "HMFW.CustomTextureImport.PendingImports";

        private static readonly HashSet<string> _created = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _pending = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _applying;
        private static bool _wasIdle;

        internal static event Action<string[], bool> AssetsChanged;

        [RunAfterAssembly("spine-unity-editor")]
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved,
            string[] movedFrom)
        {
            if ((_created.Count > 0 || _pending.Count > 0) && deleted.Length + moved.Length + movedFrom.Length > 0)
            {
                DiscardMovedOrDeleted(deleted, moved, movedFrom);
            }

            if (_created.Count > 0)
            {
                CollectTextures(imported);
            }

            // 窗口按路径判断检查结果是否过期。移动和删除需要同时检查目录和原路径。
            AssetsChanged?.Invoke(imported, false);
            AssetsChanged?.Invoke(deleted, true);
            AssetsChanged?.Invoke(moved, true);
            AssetsChanged?.Invoke(movedFrom, true);
        }

        internal static void RecordCreation(string path)
        {
            if (_applying != null && _applying.ContainsKey(path))
            {
                return;
            }

            // 创建通知可能早于本批其他资源的导入完成回调。此时不安排写回。
            if (_created.Count == 0)
            {
                EditorApplication.update -= ClearStaleCreations;
                EditorApplication.update += ClearStaleCreations;
            }

            _wasIdle = false;
            _created.Add(path);
        }

        private static void DiscardMovedOrDeleted(string[] deleted, string[] moved, string[] movedFrom)
        {
            // 原目录下的记录全部失效。目标目录可能同时加入了新图，只删除明确移动过来的路径。
            var removed = new HashSet<string>(deleted, StringComparer.OrdinalIgnoreCase);
            removed.UnionWith(movedFrom);
            bool IsRemoved(string path) => CustomTextureImportConfig.PathAndParents(path).Any(removed.Contains);
            _created.RemoveWhere(IsRemoved);
            foreach (string path in _pending.Keys.Where(IsRemoved).ToArray())
            {
                _pending.Remove(path);
            }

            foreach (string path in moved)
            {
                _created.Remove(path);
                _pending.Remove(path);
            }
        }

        private static void CollectTextures(string[] imported)
        {
            CustomTextureImportConfig config = null;
            foreach (string path in imported)
            {
                if (!_created.Remove(path))
                {
                    continue;
                }

                _wasIdle = false;
                try
                {
                    if (AssetDatabase.GetImporterType(path) != typeof(TextureImporter))
                    {
                        continue;
                    }

                    if (config == null)
                    {
                        config = CustomTextureImportConfig.Load();
                        if (config == null || !config.Enabled)
                        {
                            _created.Clear();
                            _pending.Clear();
                            return;
                        }
                    }

                    string guid = AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets);
                    if (!string.IsNullOrEmpty(guid))
                    {
                        _pending[path] = guid;
                        if (_pending.Count == 1)
                        {
                            SchedulePending();
                        }
                    }
                }
                catch (Exception exception) when (exception is not ExitGUIException)
                {
                    Debug.LogError($"判断 {path} 是否为首次导入的纹理时出错。\n{exception}", config);
                }
            }
        }

        private static void ClearStaleCreations()
        {
            // 连续两次空闲更新都没有收到完成通知，才丢弃本轮未完成的路径，避免后续重导入误用。
            if (_created.Count > 0)
            {
                bool idle = _pending.Count == 0 && _applying == null &&
                    !EditorApplication.isUpdating && !EditorApplication.isCompiling;
                if (!idle || !_wasIdle)
                {
                    _wasIdle = idle;
                    return;
                }

                _created.Clear();
            }

            EditorApplication.update -= ClearStaleCreations;
        }

        private static void SchedulePending()
        {
            if (_pending.Count > 0)
            {
                EditorApplication.delayCall -= ApplyPending;
                EditorApplication.delayCall += ApplyPending;
            }
        }

        private static void ApplyPending()
        {
            // Spine 可能在外层回调返回前再次导入图集。等整个刷新结束再读取最终设置。
            if (_applying != null || EditorApplication.isUpdating || EditorApplication.isCompiling)
            {
                SchedulePending();
                return;
            }

            if (_pending.Count == 0)
            {
                return;
            }

            // 只取走已确认的新纹理。写回时产生的新资源进入下一批，尚未完成的创建记录继续等待。
            _applying = _pending;
            _pending = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var config = CustomTextureImportConfig.Load();
                if (config != null && config.Enabled)
                {
                    ApplyBatch(config, _applying.Select(item => (item.Key, item.Value)));
                }
            }
            finally
            {
                _applying = null;
            }
        }

        /// <summary>按当前规则应用预设并返回失败数。手动设置时只允许应用检查列表中指定的预设。</summary>
        internal static int ApplyBatch(CustomTextureImportConfig config,
            IEnumerable<(string Path, string Guid)> textures, Preset expectedPreset = null)
        {
            var checker = new CustomTextureImportChecker(config);
            var changed = new List<(string Path, TextureImporter Importer)>();
            int failures = 0;
            foreach (var (path, guid) in textures)
            {
                try
                {
                    // 文件可能在检查或首次导入后被移走或替换，只有原纹理仍在原路径时才写入。
                    if (!File.Exists(path) ||
                        AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets) != guid)
                    {
                        continue;
                    }

                    var preset = checker.Match(path, out string conflict);
                    if (preset == null || expectedPreset != null && preset != expectedPreset)
                    {
                        if (conflict != null)
                        {
                            failures++;
                            Debug.LogError($"纹理 {path} 的文件规则冲突。{conflict}", config);
                        }

                        continue;
                    }

                    var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (checker.MatchesSettings(preset, importer, forImport: true))
                    {
                        continue;
                    }

                    if (preset.ApplyTo(importer))
                    {
                        changed.Add((path, importer));
                    }
                    else
                    {
                        failures++;
                        Debug.LogError($"无法将纹理预设 {preset.name} 应用到 {path}。", preset);
                    }
                }
                catch (Exception exception) when (exception is not ExitGUIException)
                {
                    failures++;
                    Debug.LogError($"处理纹理 {path} 时出错。\n{exception}", config);
                }
            }

            // 只在多张纹理实际需要写回时合并重导入。
            if (changed.Count > 1)
            {
                AssetDatabase.StartAssetEditing();
            }

            try
            {
                foreach (var item in changed)
                {
                    try
                    {
                        item.Importer.SaveAndReimport();
                    }
                    catch (Exception exception) when (exception is not ExitGUIException)
                    {
                        failures++;
                        Debug.LogError($"保存或重新导入纹理 {item.Path} 时出错。\n{exception}", config);
                    }
                }
            }
            finally
            {
                if (changed.Count > 1)
                {
                    AssetDatabase.StopAssetEditing();
                }
            }

            return failures;
        }

        private static void SavePending()
        {
            if (_created.Count == 0 && _pending.Count == 0)
            {
                return;
            }

            // 仅在脚本重载前暂存尚未处理的创建记录，不保留配置或检查结果。
            var state = new PendingImports
            {
                _createdPaths = _created.ToArray(),
                _importedPaths = _pending.Keys.ToArray(),
                _guids = _pending.Values.ToArray()
            };
            SessionState.SetString(RELOAD_KEY, JsonUtility.ToJson(state));
        }

        [InitializeOnLoadMethod]
        private static void RestorePending()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess())
            {
                return;
            }

            AssemblyReloadEvents.beforeAssemblyReload += SavePending;
            string json = SessionState.GetString(RELOAD_KEY, string.Empty);
            if (string.IsNullOrEmpty(json))
            {
                return;
            }

            SessionState.EraseString(RELOAD_KEY);
            var state = JsonUtility.FromJson<PendingImports>(json);
            foreach (string path in state._createdPaths)
            {
                RecordCreation(path);
            }

            for (int i = 0; i < state._importedPaths.Length; i++)
            {
                _pending[state._importedPaths[i]] = state._guids[i];
            }

            SchedulePending();
        }

        /// <summary>仅在脚本重载时传递本次刷新中尚未导入的路径和已导入纹理的身份。</summary>
        [Serializable]
        private sealed class PendingImports
        {
            [SerializeField] internal string[] _createdPaths;
            [SerializeField] internal string[] _importedPaths;
            [SerializeField] internal string[] _guids;
        }
    }
}
