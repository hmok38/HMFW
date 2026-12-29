using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HM;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace HMFW
{
    /// <summary>通过 HMAddressable 加载和释放资源，并将插件报告的异常转发给框架事件管理器。</summary>
    public class AssetsMgr : AssetsMgrBase
    {
        /// <summary>订阅插件的异常通知，业务层可通过 FWLoadResFailEventName 监听。</summary>
        public AssetsMgr()
        {
            HMAddressableManager.OnLoadingResException += (resName, ex) =>
            {
                try
                {
                    FW.GEventMgr.Trigger(FWLoadResFailEventName, resName, ex);
                }
                catch
                {
                    // ignored
                }
            };
        }

        /// <inheritdoc/>
        public override T Load<T>(string resName)
        {
            return HMAddressableManager.Load<T>(resName);
        }

        /// <inheritdoc/>
        public override Scene LoadScene(string sceneName, LoadSceneMode loadSceneMode = LoadSceneMode.Single,
            bool activeOnLoad = true)
        {
            return HMAddressableManager.LoadScene(sceneName, loadSceneMode, activeOnLoad);
        }

        /// <inheritdoc/>
        public override UniTask<T> LoadAsync<T>(string url)
        {
            return HM.HMAddressableManager.LoadAsync<T>(url);
        }

        /// <inheritdoc/>
        public override UniTask<Scene> LoadSceneAsync(string sceneName,
            LoadSceneMode loadSceneMode = LoadSceneMode.Single, bool activeOnLoad = true)
        {
            return HM.HMAddressableManager.LoadSceneAsync(sceneName, loadSceneMode, activeOnLoad);
        }

        /// <inheritdoc/>
        public override UniTask<List<T>> LoadAssetsAsync<T>(List<string> resNames)
        {
            return HM.HMAddressableManager.loadAssetsAsync<T>(resNames);
        }

        /// <inheritdoc/>
        public override UniTask<List<T>> LoadAssetsAsyncByGroup<T>(string groupNameOrLabel)
        {
            return HM.HMAddressableManager.LoadAssetsAsyncByGroup<T>(groupNameOrLabel);
        }

        /// <inheritdoc/>
        public override bool HasAssets(string resName)
        {
            return HM.HMAddressableManager.HasAssets(resName);
        }

        /// <inheritdoc/>
        public override void GetResourceNames(HashSet<string> loaded, HashSet<string> loading)
        {
            HMAddressableManager.GetResourceNames(loaded, loading);
        }

        /// <inheritdoc/>
        public override bool ReleaseRes(UnityEngine.Object res)
        {
            return HM.HMAddressableManager.ReleaseRes(res);
        }

        /// <inheritdoc/>
        public override void ReleaseRes(string resName)
        {
            HM.HMAddressableManager.ReleaseRes(resName);
        }

        /// <inheritdoc/>
        public override void ReleaseRes(List<string> resNames)
        {
            HM.HMAddressableManager.ReleaseRes(resNames);
        }

        /// <inheritdoc/>
        public override void ReleaseResGroup(string groupNameOrLabel)
        {
            HM.HMAddressableManager.ReleaseResGroup(groupNameOrLabel);
        }

        /// <inheritdoc/>
        public override UniTask UnloadSceneAsync(string scenePath)
        {
            return HM.HMAddressableManager.UnloadSceneAsync(scenePath);
        }

        /// <inheritdoc/>
        public override UniTask UnloadSceneAsync(Scene scene)
        {
            return HM.HMAddressableManager.UnloadSceneAsync(scene);
        }

        /// <inheritdoc/>
        public override void ClearLastVerCacheRes()
        {
            HM.HMAddressableManager.ClearLastVerCacheRes();
        }

        /// <inheritdoc/>
        public override UniTask<(List<string> assetsNames, string message)> DownloadAssetsToLocal(
            List<string> assetsNames, UnityAction<long, long, float> progressCb = null)
        {
            return HM.HMAddressableManager.DownloadAssetsToLocal(assetsNames, progressCb);
        }
    }

    /// <summary>
    /// 提供 FW.AssetsMgr 的资源和场景管理接口。请在 Unity 主线程调用。
    /// 多处使用同一资源时，需等所有使用方都用完后再释放。场景单独调用 UnloadSceneAsync 卸载。
    /// </summary>
    public abstract class AssetsMgrBase
    {
        /// <summary>
        /// 资源插件报告异常时触发的全局事件名。监听方法依次接收资源地址或目录（string）和异常（Exception）。
        /// </summary>
        public readonly string FWLoadResFailEventName = "FWLoadResFailEventName";

        /// <summary>按地址同步加载资源，加载失败时返回 null。WebGL 或资源正在异步加载时请使用 LoadAsync。</summary>
        public abstract T Load<T>(string resName) where T : UnityEngine.Object;

        /// <summary>同步取得场景，激活可能在后续帧完成。WebGL 请使用 LoadSceneAsync。</summary>
        /// <returns>可传给 UnloadSceneAsync 的场景。加载失败时返回无效场景。</returns>
        public abstract Scene LoadScene(string sceneName, LoadSceneMode loadSceneMode = LoadSceneMode.Single,
            bool activeOnLoad = true);

        /// <summary>按地址异步加载资源。同一位置、同一类型的并发请求共用一次加载，加载失败时返回 null。</summary>
        public abstract UniTask<T> LoadAsync<T>(string url) where T : UnityEngine.Object;

        /// <summary>异步加载场景，同一地址的并发请求共用一次加载。加载失败时返回无效场景。</summary>
        public abstract UniTask<Scene> LoadSceneAsync(string sceneName,
            LoadSceneMode loadSceneMode = LoadSceneMode.Single, bool activeOnLoad = true);

        /// <summary>
        /// 按地址列表异步加载资源。用完后可将原地址列表传给 <see cref="ReleaseRes(List{string})"/> 批量释放。
        /// </summary>
        /// <param name="resNames">列表不能为 null，每个地址都必须是非空字符串。</param>
        /// <returns>结果顺序与地址列表一致，加载失败的资源对应位置为 null。</returns>
        public abstract UniTask<List<T>> LoadAssetsAsync<T>(List<string> resNames) where T : UnityEngine.Object;

        /// <summary>异步加载指定目录及其分片中符合类型的资源。用完后可按同一目录调用 ReleaseResGroup。</summary>
        /// <param name="groupNameOrLabel">插件登记的业务目录路径。未登记的目录返回空列表。</param>
        public abstract UniTask<List<T>> LoadAssetsAsyncByGroup<T>(string groupNameOrLabel)
            where T : UnityEngine.Object;

        /// <summary>同步查询资源目录中是否存在该地址。此查询不能判断资源是否已加载，WebGL 不支持同步查询。</summary>
        public abstract bool HasAssets(string resName);

        /// <summary>
        /// 获取当前已加载完成和正在加载的普通资源地址。
        /// 必须在 Unity 主线程调用。方法内部不会清空传入的集合。
        /// 两个参数传入同一个集合时，可获取两类资源地址的并集。
        /// </summary>
        /// <param name="loaded">接收已加载成功且对象仍有效的资源主地址。传入 null 时跳过此类资源。</param>
        /// <param name="loading">接收加载中的资源主地址，尚未解析出位置时使用规范化的请求地址。传入 null 时跳过此类资源。</param>
        /// <exception cref="ArgumentNullException">两个集合都为 null。</exception>
        /// <exception cref="InvalidOperationException">调用线程不是 Unity 主线程。</exception>
        public abstract void GetResourceNames(HashSet<string> loaded, HashSet<string> loading);

        /// <summary>释放指向该资源对象的所有缓存记录和加载句柄。</summary>
        /// <returns>至少释放一条记录时返回 true。对象为空或没有匹配记录时返回 false。</returns>
        public abstract bool ReleaseRes(UnityEngine.Object res);

        /// <summary>
        /// 按主地址或已登记的别名释放该地址下所有位置和类型的资源。
        /// 已加载的资源立即释放，正在解析或加载的请求在完成后释放。忽略空地址和未命中的地址。
        /// </summary>
        public abstract void ReleaseRes(string resName);

        /// <summary>
        /// 在 Unity 主线程批量释放各地址下所有位置和类型的普通资源，不修改传入的列表。
        /// 已加载的记录立即释放，正在解析或加载的请求完成后再释放。方法返回时底层卸载可能尚未结束。
        /// </summary>
        /// <param name="resNames">主地址或已登记的别名列表，不能为 null。空列表不做处理，忽略 null、空字符串和未命中的地址。</param>
        /// <remarks>
        /// HMAddressable 5.1.10 只处理调用时已有的记录和请求。重复地址或别名命中同一条记录时只释放一次。
        /// </remarks>
        public abstract void ReleaseRes(List<string> resNames);

        /// <summary>按业务目录释放直属资源及其图集子资源，包含该目录的所有分片和加载类型。</summary>
        /// <param name="groupNameOrLabel">与 LoadAssetsAsyncByGroup 相同的目录路径。未登记的目录不做处理。</param>
        public abstract void ReleaseResGroup(string groupNameOrLabel);

        /// <summary>按加载地址异步卸载场景。未登记的地址不做处理，卸载失败时异常会传给调用方。</summary>
        public abstract UniTask UnloadSceneAsync(string scenePath);

        /// <summary>卸载加载时返回的场景。无效或未登记的场景不做处理，卸载失败时异常会传给调用方。</summary>
        public abstract UniTask UnloadSceneAsync(Scene scene);

        /// <summary>每个应用版本首次调用时清理旧版资源的本地缓存。</summary>
        public abstract void ClearLastVerCacheRes();

        /// <summary>将指定资源依赖的资源包下载到本地缓存，不加载资源对象。</summary>
        /// <param name="assetsNames">列表不能为空，且每个地址都必须有效。</param>
        /// <param name="progressCb">可选的进度回调，依次接收已下载字节数、总字节数和完成比例。</param>
        /// <returns>资源地址列表和结果消息。成功时消息为 Succeeded，失败时消息包含错误原因。</returns>
        public abstract UniTask<(List<string> assetsNames, string message)> DownloadAssetsToLocal(
            List<string> assetsNames, UnityAction<long, long, float> progressCb = null);
    }
}
