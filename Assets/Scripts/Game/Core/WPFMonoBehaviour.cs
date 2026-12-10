using System.Collections.Generic;
using System.Reflection;
using RiseAndSwine.Cameras;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Core
{
	public class WPFMonoBehaviour : MonoBehaviour
	{
		// The highest bit of a positive int.
		private const int HighestValueBit = 30;

		public AnimationPlayback CachedPlayback
		{
			get
			{
				if (cachedPlayback == null)
				{
					cachedPlayback = GetComponent<AnimationPlayback>();
				}
				return cachedPlayback;
			}
			set
			{
				cachedPlayback = value;
			}
		}

		public Collider CachedCollider
		{
			get
			{
				if (cachedCollider == null)
				{
					cachedCollider = GetComponent<Collider>();
				}
				return cachedCollider;
			}
			set
			{
				cachedCollider = value;
			}
		}

		public Renderer CachedRenderer
		{
			get
			{
				if (cachedRenderer == null)
				{
					cachedRenderer = GetComponent<MeshRenderer>();
				}
				return cachedRenderer;
			}
			set
			{
				cachedRenderer = value;
			}
		}

		public Rigidbody CachedRigidbody
		{
			get
			{
				if (cachedRigidbody == null)
				{
					cachedRigidbody = GetComponent<Rigidbody>();
				}
				return cachedRigidbody;
			}
			set
			{
				cachedRigidbody = value;
			}
		}

		public static IngameCamera ingameCamera
		{
			get
			{
				if (WPFMonoBehaviour.s_ingameCamera)
				{
					return WPFMonoBehaviour.s_ingameCamera;
				}
				IngameCamera[] cameras = FindObjectsByType<IngameCamera>();
				if (cameras.Length > 0)
				{
					WPFMonoBehaviour.s_ingameCamera = cameras[0];
				}
				return WPFMonoBehaviour.s_ingameCamera;
			}
		}

		public static LevelSelector levelSelector
		{
			get
			{
				if (WPFMonoBehaviour.s_levelSelector)
				{
					return WPFMonoBehaviour.s_levelSelector;
				}
				WPFMonoBehaviour.s_levelSelector = FindAnyObjectByType<LevelSelector>();
				return WPFMonoBehaviour.s_levelSelector;
			}
		}

		public static Camera hudCamera
		{
			get
			{
				if (WPFMonoBehaviour.s_hudCamera)
				{
					return WPFMonoBehaviour.s_hudCamera;
				}
				GameObject hudCameraObject = GameObject.FindGameObjectWithTag("HUDCamera");
				if (hudCameraObject)
				{
					WPFMonoBehaviour.s_hudCamera = hudCameraObject.GetComponent<Camera>();
				}
				return WPFMonoBehaviour.s_hudCamera;
			}
		}

		public static Camera mainCamera
		{
			get
			{
				if (WPFMonoBehaviour.s_mainCamera)
				{
					return WPFMonoBehaviour.s_mainCamera;
				}
				WPFMonoBehaviour.s_mainCamera = Camera.main;
				return WPFMonoBehaviour.s_mainCamera;
			}
		}

		public static LevelManager levelManager
		{
			get
			{
				if (WPFMonoBehaviour.s_levelManager)
				{
					return WPFMonoBehaviour.s_levelManager;
				}
				if (!Singleton<GameManager>.Instance.IsInGame())
				{
					return null;
				}
				LevelManager[] levelManagers = FindObjectsByType<LevelManager>();
				if (levelManagers.Length > 0)
				{
					WPFMonoBehaviour.s_levelManager = levelManagers[0];
				}
				return WPFMonoBehaviour.s_levelManager;
			}
		}

		public static EffectManager effectManager
		{
			get
			{
				if (WPFMonoBehaviour.s_effectManager)
				{
					return WPFMonoBehaviour.s_effectManager;
				}
				EffectManager[] effectManagers = FindObjectsByType<EffectManager>();
				if (effectManagers.Length > 0)
				{
					WPFMonoBehaviour.s_effectManager = effectManagers[0];
				}
				return WPFMonoBehaviour.s_effectManager;
			}
		}

		public static GameData gameData
		{
			get
			{
				if (WPFMonoBehaviour.s_gameData)
				{
					return WPFMonoBehaviour.s_gameData;
				}
				WPFMonoBehaviour.s_gameData = Singleton<GameManager>.Instance.gameData;
				return WPFMonoBehaviour.s_gameData;
			}
		}

		public static Vector3 ScreenToZ0(Vector3 pos)
		{
			if (WPFMonoBehaviour.ingameCamera && WPFMonoBehaviour.ingameCamera.GetComponent<Camera>().orthographic)
			{
				Camera orthographicCamera = WPFMonoBehaviour.mainCamera;
				pos.z = orthographicCamera.farClipPlane;
				Vector3 orthographicPoint = orthographicCamera.ScreenToWorldPoint(pos);
				orthographicPoint.z = 0f;
				return orthographicPoint;
			}
			Camera camera = WPFMonoBehaviour.mainCamera;
			pos.z = camera.farClipPlane;
			Vector3 worldPoint = camera.ScreenToWorldPoint(pos);
			worldPoint.z = 0f;
			return worldPoint;
		}

		public static T FindSceneObjectOfType<T>() where T : Object
		{
			T[] objects = FindObjectsByType<T>();
			if (objects.Length > 0)
			{
				return objects[0];
			}
			return (T)((object)null);
		}

		public static int GetNumberOfHighestBit(int val)
		{
			for (int bitIndex = HighestValueBit; bitIndex >= 0; bitIndex--)
			{
				bool isBitSet = (val & 1 << bitIndex) != 0;
				if (isBitSet)
				{
					return bitIndex;
				}
			}
			return -1;
		}

		public static Vector3 ClipAgainstViewport(Vector3 pos1, Vector3 pos2)
		{
			Camera camera = WPFMonoBehaviour.mainCamera;
			Vector3 viewportStart = camera.WorldToViewportPoint(pos1);
			Vector3 viewportEnd = camera.WorldToViewportPoint(pos2);
			Vector3 viewportDelta = viewportEnd - viewportStart;
			float clipFraction = 1f;
			if (viewportDelta.x < 0f)
			{
				float leftFraction = viewportStart.x / -viewportDelta.x;
				if (leftFraction < clipFraction)
				{
					clipFraction = leftFraction;
				}
			}
			if (viewportDelta.y < 0f)
			{
				float bottomFraction = viewportStart.y / -viewportDelta.y;
				if (bottomFraction < clipFraction)
				{
					clipFraction = bottomFraction;
				}
			}
			if (viewportDelta.x > 0f)
			{
				float rightFraction = (1f - viewportStart.x) / viewportDelta.x;
				if (rightFraction < clipFraction)
				{
					clipFraction = rightFraction;
				}
			}
			if (viewportDelta.y > 0f)
			{
				float topFraction = (1f - viewportStart.y) / viewportDelta.y;
				if (topFraction < clipFraction)
				{
					clipFraction = topFraction;
				}
			}
			return camera.ViewportToWorldPoint(viewportStart + viewportDelta * clipFraction);
		}

		public T[] GetComponentsOnlyInChildren<T>() where T : Component
		{
			List<T> components = new List<T>();
			for (int childIndex = 0; childIndex < transform.childCount; childIndex++)
			{
				components.AddRange(transform.GetChild(childIndex).GetComponentsInChildren<T>());
			}
			return components.ToArray();
		}

		public List<T> GetActiveComponents<T>() where T : Component
		{
			List<T> activeComponents = new List<T>(GetComponentsInChildren<T>(true));
			int index = 0;
			while (index < activeComponents.Count)
			{
				T component = activeComponents[index];
				PropertyInfo enabledProperty = component.GetType().GetProperty("enabled");
				bool isEnabled = true;
				if (enabledProperty != null && enabledProperty.PropertyType == typeof(bool))
				{
					isEnabled = (bool)enabledProperty.GetValue(activeComponents[index], null);
				}
				if (!isEnabled || !activeComponents[index].gameObject.activeSelf)
				{
					// Removing shifts the next element into i, so the loop stays on i.
					activeComponents.RemoveAt(index);
					continue;
				}
				index++;
			}
			return activeComponents;
		}

		private AnimationPlayback cachedPlayback;

		private Collider cachedCollider;

		private Renderer cachedRenderer;

		private Rigidbody cachedRigidbody;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			WPFMonoBehaviour.s_ingameCamera = null;
			WPFMonoBehaviour.s_hudCamera = null;
			WPFMonoBehaviour.s_mainCamera = null;
			WPFMonoBehaviour.s_levelManager = null;
			WPFMonoBehaviour.s_gameData = null;
			WPFMonoBehaviour.s_effectManager = null;
			WPFMonoBehaviour.s_levelSelector = null;
		}

		protected static IngameCamera s_ingameCamera;

		protected static Camera s_hudCamera;

		protected static Camera s_mainCamera;

		protected static LevelManager s_levelManager;

		protected static GameData s_gameData;

		protected static EffectManager s_effectManager;

		protected static LevelSelector s_levelSelector;
	}
}
