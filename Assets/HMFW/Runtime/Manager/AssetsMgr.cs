using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HM;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace HMFW
{
    /// <summary>
    /// 资源管理器
    /// </summary>
    public class AssetsMgr : AssetsMgrBase
    {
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

        public override T Load<T>(string resName)
        {
            return HMAddressableManager.Load<T>(resName);
        }

        public override Scene LoadScene(string sceneName, LoadSceneMode loadSceneMode = LoadSceneMode.Single,
            bool activeOnLoad = true)
        {
            return HMAddressableManager.LoadScene(sceneName, loadSceneMode, activeOnLoad);
        }

        public override UniTask<T> LoadAsync<T>(string url)
        {
            return HM.HMAddressableManager.LoadAsync<T>(url);
        }


        public override UniTask<Scene> LoadSceneAsync(string sceneName,
            LoadSceneMode loadSceneMode = LoadSceneMode.Single, bool activeOnLoad = true)
        {
            return HM.HMAddressableManager.LoadSceneAsync(sceneName, loadSceneMode, activeOnLoad);
        }

        public override UniTask<List<T>> LoadAssetsAsync<T>(List<string> resNames)
        {
            return HM.HMAddressableManager.loadAssetsAsync<T>(resNames);
        }

        public override UniTask<List<T>> LoadAssetsAsyncByGroup<T>(string groupNameOrLabel)
        {
            return HM.HMAddressableManager.LoadAssetsAsyncByGroup<T>(groupNameOrLabel);
        }

        public override bool HasAssets(string resName)
        {
            return HM.HMAddressableManager.HasAssets(resName);
        }

        /// <inheritdoc/>
        public override void GetResourceNames(HashSet<string> loaded, HashSet<string> loading)
        {
            HMAddressableManager.GetResourceNames(loaded, loading);
        }

        public override bool ReleaseRes(UnityEngine.Object res)
        {
            return HM.HMAddressableManager.ReleaseRes(res);
        }

        public override void ReleaseRes(string resName)
        {
            HM.HMAddressableManager.ReleaseRes(resName);
        }

        public override void ReleaseResGroup(string groupNameOrLabel)
        {
            HM.HMAddressableManager.ReleaseResGroup(groupNameOrLabel);
        }

        public override UniTask UnloadSceneAsync(string scenePath)
        {
            return HM.HMAddressableManager.UnloadSceneAsync(scenePath);
        }

        public override UniTask UnloadSceneAsync(Scene scene)
        {
            return HM.HMAddressableManager.UnloadSceneAsync(scene);
        }

        public override void ClearLastVerCacheRes()
        {
            HM.HMAddressableManager.ClearLastVerCacheRes();
        }

        /// <summary>
        /// 下载一些资源到本地缓存,但不加载,如果已经下载过则不会重复下载
        /// 整个组的资源都会下载
        /// </summary>
        /// <param name="assetsNames"></param>
        /// <param name="progressCb"></param>
        /// <returns></returns>
        public override UniTask<(List<string> assetsNames, string message)> DownloadAssetsToLocal(
            List<string> assetsNames, UnityAction<long, long, float> progressCb = null)
        {
            return HM.HMAddressableManager.DownloadAssetsToLocal(assetsNames, progressCb);
        }
    }

    public abstract class AssetsMgrBase
    {
        /// <summary>
        /// 加载资源失败事件,参数1:字符串 加载失败的资源名字 参数2:Exception 具体错误类
        /// 业务可以根据阶段不同监听此事件以采取不同的处理手段(进入游戏阶段->弹出网络问题重试弹窗 ,游戏场景->忽略或者更换场景)
        /// </summary>
        public readonly string FWLoadResFailEventName = "FWLoadResFailEventName";

        /// <summary>
        /// 加载资源 同步加载,尽量使用异步加载
        /// </summary>
        /// <param name="resName"></param>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        public abstract T Load<T>(string resName) where T : UnityEngine.Object;

        /// <summary>
        /// 同步加载场景
        /// 如果要手动释放,请保留好这个SceneInstance释放的时候需要它
        /// </summary>
        /// <param name="sceneName"></param>
        /// <param name="loadSceneMode"></param>
        /// <param name="activeOnLoad"></param>
        /// <returns></returns>
        public abstract Scene LoadScene(string sceneName, LoadSceneMode loadSceneMode = LoadSceneMode.Single,
            bool activeOnLoad = true);

        public abstract UniTask<T> LoadAsync<T>(string url) where T : UnityEngine.Object;

        public abstract UniTask<Scene> LoadSceneAsync(string sceneName,
            LoadSceneMode loadSceneMode = LoadSceneMode.Single, bool activeOnLoad = true);

        /// <summary>
        /// 加载多个资源
        /// </summary>
        /// <param name="resNames"></param>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        public abstract UniTask<List<T>> LoadAssetsAsync<T>(List<string> resNames) where T : UnityEngine.Object;

        /// <summary>
        /// 通过组或者标签加载多个资源
        /// </summary>
        /// <param name="groupNameOrLabel"></param>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        public abstract UniTask<List<T>> LoadAssetsAsyncByGroup<T>(string groupNameOrLabel)
            where T : UnityEngine.Object;

        /// <summary>
        /// 判断是否有资源
        /// </summary>
        /// <param name="resName"></param>
        /// <returns></returns>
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

        public abstract bool ReleaseRes(UnityEngine.Object res);

        public abstract void ReleaseRes(string resName);

        /// <summary>
        /// 通过组名或者标签释放多个资源
        /// </summary>
        /// <param name="groupNameOrLabel"></param>
        public abstract void ReleaseResGroup(string groupNameOrLabel);

        public abstract UniTask UnloadSceneAsync(string scenePath);

        public abstract UniTask UnloadSceneAsync(Scene scene);

        /// <summary>清理之前版本的缓存资源</summary>
        public abstract void ClearLastVerCacheRes();

        /// <summary>
        /// 下载一些资源到本地缓存,但不加载,如果已经下载过则不会重复下载
        /// 整个组的资源都会下载
        /// </summary>
        /// <param name="assetsNames"></param>
        /// <param name="progressCb"></param>
        /// <returns></returns>
        public abstract UniTask<(List<string> assetsNames, string message)> DownloadAssetsToLocal(
            List<string> assetsNames, UnityAction<long, long, float> progressCb = null);
    }
}
