using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build;
using UnityEngine;

namespace HMFW.Editor
{
    /// <summary>项目共享的热更清单输出设置。保存分组的资源 GUID，重命名分组后仍然有效。</summary>
    [FilePath("ProjectSettings/HMFWClassCollector.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class FrameworkClassCollectorSettings : ScriptableSingleton<FrameworkClassCollectorSettings>
    {
        [SerializeField] private string _hotFolder = "";
        [SerializeField] private string _groupGuid = "";

        internal string HotFolder => _hotFolder;
        internal bool HasHotFolder => !string.IsNullOrEmpty(_hotFolder);
        internal AddressableAssetGroup Group => string.IsNullOrEmpty(_groupGuid) ? null :
            AssetDatabase.LoadAssetAtPath<AddressableAssetGroup>(AssetDatabase.GUIDToAssetPath(_groupGuid));

        // 窗口可指定分组。构建准备时可补登记。AA 选定构建输入后只能核对已有条目。
        private enum GroupAction { SetGroup, AddMissing, CheckOnly }

        internal void CollectSaved(bool canAddEntries)
        {
            var group = Group;
            Collect(Validate(_hotFolder, group), group, canAddEntries ? GroupAction.AddMissing : GroupAction.CheckOnly);
        }

        internal void SaveAndCollect(string folder, AddressableAssetGroup group)
        {
            folder = Validate(folder, group);
            Collect(folder, group, GroupAction.SetGroup);
            _hotFolder = folder;
            _groupGuid = folder.Length == 0 ? "" : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(group));
            Save(true);
        }

        private static void Collect(string folder, AddressableAssetGroup group, GroupAction action)
        {
            var paths = FrameworkClassCollector.Collect(folder, requireExistingCopies: action == GroupAction.CheckOnly);
            if (paths.Count == 0) return;
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            bool changed = false;
            foreach (var path in paths)
            {
                var guid = AssetDatabase.AssetPathToGUID(path);
                var entry = settings.FindAssetEntry(guid, true);
                if (entry?.parentGroup == group) continue;
                // AA 的增量构建可把静态组中有变化的资源移到更新组，保留它已经选好的位置。
                if (action != GroupAction.SetGroup && group.GetSchema<ContentUpdateGroupSchema>()?.StaticContent == true &&
                    entry?.parentGroup.GetSchema<ContentUpdateGroupSchema>()?.StaticContent == false &&
                    entry.parentGroup.GetSchema<BundledAssetGroupSchema>()?.IncludeInBuild == true) continue;
                // AA 收集完构建输入后，新增分组条目要到下次构建才会生效。
                if (action == GroupAction.CheckOnly || (action == GroupAction.AddMissing && entry != null))
                    throw new BuildFailedException($"清单 {path} 未在指定热更分组 {group.Name} 中，请在「HMFW/收集框架子类」中保存并收集。");
                if (string.IsNullOrEmpty(guid) || settings.CreateOrMoveEntry(guid, group) == null)
                    throw new BuildFailedException($"无法将清单 {path} 加入 {group.Name}。");
                changed = true;
            }
            if (changed) AssetDatabase.SaveAssets();
        }

        private static string Validate(string folder, AddressableAssetGroup group)
        {
            folder = (folder ?? "").Trim().Replace('\\', '/');
            if (folder.Length == 0) return "";
            folder = folder.TrimEnd('/');
            var parts = folder.Split('/');
            if (parts.Length < 2 || parts[0] != "Assets" || parts.Any(part => string.IsNullOrWhiteSpace(part) ||
                part != part.Trim() || part.EndsWith(".", StringComparison.Ordinal) || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                part.Equals("Resources", StringComparison.OrdinalIgnoreCase) || part.Equals("Editor", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("StreamingAssets", StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("请填写 Assets 下的项目相对目录，如 Assets/Bundles/FrameworkClasses。");
            if (group == null || AddressableAssetSettingsDefaultObject.Settings == null ||
                !AddressableAssetSettingsDefaultObject.Settings.groups.Contains(group))
                throw new ArgumentException("请选择当前 Addressables 设置中的热更分组。");
            var schema = group.GetSchema<BundledAssetGroupSchema>();
            if (group.ReadOnly || schema == null || !schema.IncludeInBuild)
                throw new ArgumentException($"请选择可写且已启用 Include In Build 的资源分组，当前为 {group.Name}。");
            return folder;
        }
    }
}
