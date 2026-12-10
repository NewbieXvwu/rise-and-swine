using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Networking;
using RiseAndSwine.Levels;

namespace RiseAndSwine.Core
{
	/// <summary>Loads and unloads the game's AssetBundles. The one instance lives across scenes, checks the bundles once the splash screen has loaded, and unloads the episode bundles when the player goes back to the main menu or the episode selection.</summary>
	public class Bundle : MonoBehaviour
	{
		private void Awake()
		{
			if (Bundle.instance == null)
			{
				Bundle.instance = this;
				EventManager.Connect(this, new EventManager.OnEvent<LoadLevelEvent>(OnLoadLevelEvent));
				Bundle.checkingBundles = true;
				if (SceneManager.GetActiveScene().name.Equals("SplashScreen"))
				{
					StartCoroutine(CheckAssetBundles());
				}
				else
				{
					StartCoroutine(DelayAssetChecking());
				}
				DontDestroyOnLoad(gameObject);
				return;
			}
			Destroy(this);
		}

		private IEnumerator DelayAssetChecking()
		{
			while (!SceneManager.GetActiveScene().name.Equals("SplashScreen"))
			{
				yield return null;
			}
			yield return null;
			StartCoroutine(CheckAssetBundles());
			yield break;
		}

		private void OnDestroy()
		{
			if (this != Bundle.instance)
			{
				return;
			}
			if (Bundle.bundleObjects != null)
			{
				foreach (KeyValuePair<string, BundleObject> keyValuePair in Bundle.bundleObjects)
				{
					Bundle.bundleObjects[keyValuePair.Key].UnloadBundle(true);
				}
			}
			EventManager.Disconnect(new EventManager.OnEvent<LoadLevelEvent>(OnLoadLevelEvent));
			Bundle.bundleObjects = null;
			Bundle.initialized = false;
		}

		public static void UnloadAssetBundle(string bundleId, bool unloadAllLoadedObjects)
		{
			if (Bundle.bundleObjects == null)
			{
				return;
			}
			BundleObject bundleObject;
			if (Bundle.bundleObjects.TryGetValue(bundleId, out bundleObject) && bundleObject.IsAssetBundleInMemory)
			{
				bundleObject.UnloadBundle(unloadAllLoadedObjects);
			}
		}

		private IEnumerator CheckAssetBundles(bool offlineMode = false)
		{
			if (checkAssetBundleCount == 0)
			{
				Bundle.bundleObjects = new Dictionary<string, BundleObject>();
			}
			Bundle.initialized = false;
			checkAssetBundleCount++;
			for (int i = 0; i < assetBundles.Count; i++)
			{
				string bundleId = assetBundles[i].assetBundleId;
				BundleObject bo;
				if (Bundle.bundleObjects.ContainsKey(bundleId))
				{
					bo = Bundle.bundleObjects[bundleId];
				}
				else
				{
					bo = new BundleObject(bundleId, "unity3d", assetBundles[i].loadAtStart, string.Empty);
				}
				string path = Path.Combine(UnityEngine.Application.streamingAssetsPath, "AssetBundles/" + bo.BundleFileName);
				bo.SetBundleLocation(path);
				if (!Bundle.bundleObjects.ContainsKey(bundleId))
				{
					Bundle.bundleObjects.Add(bundleId, bo);
				}
			}
			foreach (KeyValuePair<string, BundleObject> keyValuePair2 in Bundle.bundleObjects)
			{
				if (keyValuePair2.Value.LoadAtStart)
				{
					string bundleId = keyValuePair2.Key;
					StartCoroutine(LoadAssetBundle(bundleId, delegate
					{
						BundleLoaded(bundleId);
					}));
				}
			}
			Bundle.checkingBundles = false;
			yield break;
		}

		private IEnumerator LoadAssetBundle(string bundleId, Action onFinish)
		{
			if (Bundle.bundleObjects == null || !Bundle.bundleObjects.ContainsKey(bundleId))
			{
				yield break;
			}
			BundleObject bo = Bundle.bundleObjects[bundleId];
			if (bo.IsAssetBundleInMemory)
			{
				if (onFinish != null)
				{
					onFinish();
				}
				yield break;
			}
			string path = bo.BundleLocation;
			if (!string.IsNullOrEmpty(path))
			{
#if UNITY_WEBGL && !UNITY_EDITOR
	            UnityWebRequest request = UnityWebRequestAssetBundle.GetAssetBundle(path);
	            yield return request.SendWebRequest();

	            if (request.result != UnityWebRequest.Result.Success)
	            {
	                Debug.LogError(request.error);
	            }
	            else
	            {
	                bo.SetLoadedBundle(DownloadHandlerAssetBundle.GetContent(request));
	                if (onFinish != null) onFinish();
	            }
#else
				AssetBundleCreateRequest request = AssetBundle.LoadFromFileAsync(path);
				yield return request;
				AssetBundle assetBundle = request.assetBundle;
				if (assetBundle != null)
				{
					assetBundle.name = bo.BundleId;
					bo.SetLoadedBundle(assetBundle);
					if (onFinish != null)
					{
						onFinish();
					}
				}
#endif
			}
			yield break;
		}

		public static void LoadBundleAsync(string bundleId, Action onFinish = null)
		{
			if (Bundle.IsBundleLoaded(bundleId))
			{
				return;
			}
			Bundle.instance.StartCoroutine(Bundle.instance.LoadAssetBundle(bundleId, onFinish));
		}

		public static bool IsBundleLoaded(string bundleId)
		{
			return Bundle.bundleObjects != null && Bundle.bundleObjects.ContainsKey(bundleId) && Bundle.bundleObjects[bundleId].IsAssetBundleInMemory;
		}

		public static bool HasBundle(string bundleId)
		{
			return Bundle.bundleObjects != null && Bundle.bundleObjects.ContainsKey(bundleId) && !string.IsNullOrEmpty(Bundle.bundleObjects[bundleId].BundleLocation);
		}

		public static string GetAssetBundleID(int episodeIndex)
		{
			switch (episodeIndex)
			{
				default:
					return Bundle.instance.assetBundles[0].assetBundleId;
				case 1:
					return Bundle.instance.assetBundles[2].assetBundleId;
				case 2:
					return Bundle.instance.assetBundles[3].assetBundleId;
				case 3:
					return Bundle.instance.assetBundles[1].assetBundleId;
				case 4:
					return Bundle.instance.assetBundles[4].assetBundleId;
				case 5:
					return Bundle.instance.assetBundles[5].assetBundleId;
			}
		}

		public static T LoadObject<T>(string bundleId, string objectName) where T : UnityEngine.Object
		{
			if (string.IsNullOrEmpty(objectName))
			{
				return default(T);
			}
			if (Bundle.bundleObjects == null)
			{
				return default(T);
			}
			if (!Bundle.bundleObjects.ContainsKey(bundleId))
			{
				return default(T);
			}
			if (!Bundle.bundleObjects[bundleId].IsAssetBundleInMemory)
			{
				return default(T);
			}
			try
			{
				return (T)Bundle.bundleObjects[bundleId].LoadedAssetBundle.LoadAsset(objectName, typeof(T));
			}
			catch
			{
				return default(T);
			}
		}

		public static T LoadObject<T>(string objectName) where T : UnityEngine.Object
		{
			if (string.IsNullOrEmpty(objectName))
			{
				return default(T);
			}
			T t = default(T);
			foreach (KeyValuePair<string, BundleObject> keyValuePair in Bundle.bundleObjects)
			{
				t = Bundle.LoadObject<T>(keyValuePair.Key, objectName);
				if (!EqualityComparer<T>.Default.Equals(t, default(T)))
				{
					break;
				}
			}
			return t;
		}

		private void BundleLoaded(string bundleId)
		{
			int loadAtStartCount = 0;
			int inMemoryCount = 0;
			foreach (KeyValuePair<string, BundleObject> keyValuePair in Bundle.bundleObjects)
			{
				if (keyValuePair.Value.LoadAtStart)
				{
					loadAtStartCount++;
				}
				if (keyValuePair.Value.IsAssetBundleInMemory)
				{
					inMemoryCount++;
				}
			}
			if (loadAtStartCount == inMemoryCount)
			{
				Bundle.initialized = true;
				if (Bundle.AssetBundlesLoaded != null)
				{
					Bundle.AssetBundlesLoaded();
				}
			}
		}

		private void OnLoadLevelEvent(LoadLevelEvent data)
		{
			string levelName = data.levelName;
			if (!string.IsNullOrEmpty(levelName) && (levelName == "MainMenu" || levelName == "EpisodeSelection"))
			{
				for (int i = 0; i < assetBundles.Count; i++)
				{
					if (assetBundles[i].assetBundleId.StartsWith("Episode"))
					{
						Bundle.UnloadAssetBundle(assetBundles[i].assetBundleId, true);
					}
				}
			}
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			Bundle.AssetBundlesLoaded = null;
			Bundle.AssetBundleLoadFailed = null;
			Bundle.instance = null;
			Bundle.bundleObjects = null;
			Bundle.checkingBundles = false;
			Bundle.initialized = false;
		}

		public static Action AssetBundlesLoaded;

		public static Action AssetBundleLoadFailed;

		private static Bundle instance;

		private static Dictionary<string, BundleObject> bundleObjects;

		private int checkAssetBundleCount;

		public static bool checkingBundles;

		public static bool initialized;

		public List<LoadObject> assetBundles;

		public GameObject exitConfirmation;

		/// <summary>One AssetBundle Bundle knows about: its id, file name and location, whether to load it at start, and the loaded bundle while it is in memory.</summary>
		public class BundleObject
		{
			public BundleObject(string newBundleId, string newBundleFileExtension, bool newLoadAtStart, string newBundleLocation = "")
			{
				bundleLocation = newBundleLocation;
				bundleId = newBundleId;
				bundleFileExtension = newBundleFileExtension;
				loadAtStart = newLoadAtStart;
			}

			public string BundleFileName
			{
				get
				{
					return bundleId + "." + bundleFileExtension;
				}
			}

			public string BundleId
			{
				get
				{
					return bundleId;
				}
			}

			public string BundleLocation
			{
				get
				{
					return bundleLocation;
				}
			}

			public bool LoadAtStart
			{
				get
				{
					return loadAtStart;
				}
			}

			public bool IsAssetBundleInMemory
			{
				get
				{
					return assetBundle != null;
				}
			}

			public AssetBundle LoadedAssetBundle
			{
				get
				{
					return assetBundle;
				}
			}

			public void SetBundleLocation(string newBundleLocation)
			{
				bundleLocation = newBundleLocation;
			}

			public void SetLoadedBundle(AssetBundle newAssetBundle)
			{
				assetBundle = newAssetBundle;
			}

			public void UnloadBundle(bool unloadAllObjects)
			{
				if (assetBundle == null)
				{
					return;
				}
				assetBundle.Unload(unloadAllObjects);
				assetBundle = null;
			}

			private string bundleId;

			private string bundleFileExtension;

			private string bundleLocation;

			private bool loadAtStart;

			private AssetBundle assetBundle;
		}
	}
}
