using System;
using System.IO;
using UnityEditor;

namespace HM.HMFW.Editor
{
    /// <summary>在主进程记录即将生成 .meta 的资源路径，导入完成后再判断是否为新纹理。</summary>
    internal sealed class CustomTextureCreationProcessor : AssetModificationProcessor
    {
        private static void OnWillCreateAsset(string path)
        {
            // 普通文件的创建通知不能说明是否随附了导入设置。创建阶段只检查配置文件是否存在。
            const string SUFFIX = ".meta";
            if (!path.EndsWith(SUFFIX, StringComparison.OrdinalIgnoreCase) ||
                AssetDatabase.IsAssetImportWorkerProcess())
            {
                return;
            }

            path = CustomTextureImportConfig.NormalizePath(path);
            if (path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(CustomTextureImportConfig.ASSET_PATH) && !File.Exists(path))
            {
                CustomTextureImportPostprocessor.RecordCreation(path.Substring(0, path.Length - SUFFIX.Length));
            }
        }
    }
}
