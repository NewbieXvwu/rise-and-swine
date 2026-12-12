using RiseAndSwine.Cameras;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>
	/// The scene's well-known objects: each is looked up the first time it is asked for
	/// and again once the one found has been destroyed, so a reference never outlives its scene.
	/// </summary>
	public static class SceneObjects
	{
		public static IngameCamera IngameCamera
		{
			get
			{
				if (s_ingameCamera)
				{
					return s_ingameCamera;
				}
				IngameCamera[] cameras = UnityEngine.Object.FindObjectsByType<IngameCamera>();
				if (cameras.Length > 0)
				{
					s_ingameCamera = cameras[0];
				}
				return s_ingameCamera;
			}
		}

		public static LevelSelector LevelSelector
		{
			get
			{
				if (s_levelSelector)
				{
					return s_levelSelector;
				}
				s_levelSelector = UnityEngine.Object.FindAnyObjectByType<LevelSelector>();
				return s_levelSelector;
			}
		}

		public static Camera HudCamera
		{
			get
			{
				if (CachedHudCamera)
				{
					return CachedHudCamera;
				}
				GameObject hudCameraObject = GameObject.FindGameObjectWithTag("HUDCamera");
				if (hudCameraObject)
				{
					CachedHudCamera = hudCameraObject.GetComponent<Camera>();
				}
				return CachedHudCamera;
			}
		}

		public static Camera MainCamera
		{
			get
			{
				if (s_mainCamera)
				{
					return s_mainCamera;
				}
				s_mainCamera = Camera.main;
				return s_mainCamera;
			}
		}

		public static LevelManager LevelManager
		{
			get
			{
				if (s_levelManager)
				{
					return s_levelManager;
				}
				if (!Singleton<GameManager>.Instance.IsInGame())
				{
					return null;
				}
				LevelManager[] levelManagers = UnityEngine.Object.FindObjectsByType<LevelManager>();
				if (levelManagers.Length > 0)
				{
					s_levelManager = levelManagers[0];
				}
				return s_levelManager;
			}
		}

		public static EffectManager EffectManager
		{
			get
			{
				if (s_effectManager)
				{
					return s_effectManager;
				}
				EffectManager[] effectManagers = UnityEngine.Object.FindObjectsByType<EffectManager>();
				if (effectManagers.Length > 0)
				{
					s_effectManager = effectManagers[0];
				}
				return s_effectManager;
			}
		}

		public static Vector3 ScreenToZ0(Vector3 pos)
		{
			if (IngameCamera && IngameCamera.GetComponent<Camera>().orthographic)
			{
				Camera orthographicCamera = MainCamera;
				pos.z = orthographicCamera.farClipPlane;
				Vector3 orthographicPoint = orthographicCamera.ScreenToWorldPoint(pos);
				orthographicPoint.z = 0f;
				return orthographicPoint;
			}
			Camera camera = MainCamera;
			pos.z = camera.farClipPlane;
			Vector3 worldPoint = camera.ScreenToWorldPoint(pos);
			worldPoint.z = 0f;
			return worldPoint;
		}

		public static T FindFirst<T>() where T : Object
		{
			T[] objects = UnityEngine.Object.FindObjectsByType<T>();
			if (objects.Length > 0)
			{
				return objects[0];
			}
			return (T)((object)null);
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_ingameCamera = null;
			CachedHudCamera = null;
			s_mainCamera = null;
			s_levelManager = null;
			s_effectManager = null;
			s_levelSelector = null;
		}

		private static IngameCamera s_ingameCamera;

		internal static Camera CachedHudCamera;

		private static Camera s_mainCamera;

		private static LevelManager s_levelManager;

		private static EffectManager s_effectManager;

		private static LevelSelector s_levelSelector;
	}
}
