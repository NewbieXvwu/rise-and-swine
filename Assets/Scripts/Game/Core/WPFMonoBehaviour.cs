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
				if (s_ingameCamera)
				{
					return s_ingameCamera;
				}
				IngameCamera[] cameras = FindObjectsByType<IngameCamera>();
				if (cameras.Length > 0)
				{
					s_ingameCamera = cameras[0];
				}
				return s_ingameCamera;
			}
		}

		public static LevelSelector levelSelector
		{
			get
			{
				if (s_levelSelector)
				{
					return s_levelSelector;
				}
				s_levelSelector = FindAnyObjectByType<LevelSelector>();
				return s_levelSelector;
			}
		}

		public static Camera hudCamera
		{
			get
			{
				if (s_hudCamera)
				{
					return s_hudCamera;
				}
				GameObject hudCameraObject = GameObject.FindGameObjectWithTag("HUDCamera");
				if (hudCameraObject)
				{
					s_hudCamera = hudCameraObject.GetComponent<Camera>();
				}
				return s_hudCamera;
			}
		}

		public static Camera mainCamera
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

		public static LevelManager levelManager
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
				LevelManager[] levelManagers = FindObjectsByType<LevelManager>();
				if (levelManagers.Length > 0)
				{
					s_levelManager = levelManagers[0];
				}
				return s_levelManager;
			}
		}

		public static EffectManager effectManager
		{
			get
			{
				if (s_effectManager)
				{
					return s_effectManager;
				}
				EffectManager[] effectManagers = FindObjectsByType<EffectManager>();
				if (effectManagers.Length > 0)
				{
					s_effectManager = effectManagers[0];
				}
				return s_effectManager;
			}
		}

		public static GameData gameData
		{
			get
			{
				if (s_gameData)
				{
					return s_gameData;
				}
				s_gameData = Singleton<GameManager>.Instance.gameData;
				return s_gameData;
			}
		}

#if UNITY_EDITOR
		// PartSampleTestSupport swaps the GameData the scene reads for a copy
		// whose sounds are stand-ins. The samples run only in the Editor, so
		// the hook is compiled only there and the player IL does not change.
		internal static GameData GameDataForTests
		{
			get => s_gameData;
			set => s_gameData = value;
		}
#endif

		public static Vector3 ScreenToZ0(Vector3 pos)
		{
			if (ingameCamera && ingameCamera.GetComponent<Camera>().orthographic)
			{
				Camera orthographicCamera = mainCamera;
				pos.z = orthographicCamera.farClipPlane;
				Vector3 orthographicPoint = orthographicCamera.ScreenToWorldPoint(pos);
				orthographicPoint.z = 0f;
				return orthographicPoint;
			}
			Camera camera = mainCamera;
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
			Camera camera = mainCamera;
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
			s_ingameCamera = null;
			s_hudCamera = null;
			s_mainCamera = null;
			s_levelManager = null;
			s_gameData = null;
			s_effectManager = null;
			s_levelSelector = null;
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
