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
				IngameCamera[] array = FindObjectsByType<IngameCamera>();
				if (array.Length > 0)
				{
					WPFMonoBehaviour.s_ingameCamera = array[0];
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
				GameObject gameObject = GameObject.FindGameObjectWithTag("HUDCamera");
				if (gameObject)
				{
					WPFMonoBehaviour.s_hudCamera = gameObject.GetComponent<Camera>();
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
				LevelManager[] array = FindObjectsByType<LevelManager>();
				if (array.Length > 0)
				{
					WPFMonoBehaviour.s_levelManager = array[0];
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
				EffectManager[] array = FindObjectsByType<EffectManager>();
				if (array.Length > 0)
				{
					WPFMonoBehaviour.s_effectManager = array[0];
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
				Camera mainCamera = WPFMonoBehaviour.mainCamera;
				pos.z = mainCamera.farClipPlane;
				Vector3 result = mainCamera.ScreenToWorldPoint(pos);
				result.z = 0f;
				return result;
			}
			Camera mainCamera2 = WPFMonoBehaviour.mainCamera;
			pos.z = mainCamera2.farClipPlane;
			Vector3 result2 = mainCamera2.ScreenToWorldPoint(pos);
			result2.z = 0f;
			return result2;
		}

		public static T FindSceneObjectOfType<T>() where T : Object
		{
			T[] array = FindObjectsByType<T>();
			if (array.Length > 0)
			{
				return array[0];
			}
			return (T)((object)null);
		}

		public static int GetNumberOfHighestBit(int val)
		{
			for (int i = 30; i >= 0; i--)
			{
				bool flag = (val & 1 << i) != 0;
				if (flag)
				{
					return i;
				}
			}
			return -1;
		}

		public static Vector3 ClipAgainstViewport(Vector3 pos1, Vector3 pos2)
		{
			Camera mainCamera = WPFMonoBehaviour.mainCamera;
			Vector3 vector = mainCamera.WorldToViewportPoint(pos1);
			Vector3 a = mainCamera.WorldToViewportPoint(pos2);
			Vector3 a2 = a - vector;
			float num = 1f;
			if (a2.x < 0f)
			{
				float num2 = vector.x / -a2.x;
				if (num2 < num)
				{
					num = num2;
				}
			}
			if (a2.y < 0f)
			{
				float num3 = vector.y / -a2.y;
				if (num3 < num)
				{
					num = num3;
				}
			}
			if (a2.x > 0f)
			{
				float num4 = (1f - vector.x) / a2.x;
				if (num4 < num)
				{
					num = num4;
				}
			}
			if (a2.y > 0f)
			{
				float num5 = (1f - vector.y) / a2.y;
				if (num5 < num)
				{
					num = num5;
				}
			}
			return mainCamera.ViewportToWorldPoint(vector + a2 * num);
		}

		public T[] GetComponentsOnlyInChildren<T>() where T : Component
		{
			List<T> list = new List<T>();
			for (int i = 0; i < transform.childCount; i++)
			{
				list.AddRange(transform.GetChild(i).GetComponentsInChildren<T>());
			}
			return list.ToArray();
		}

		public List<T> GetActiveComponents<T>() where T : Component
		{
			List<T> list = new List<T>(GetComponentsInChildren<T>(true));
			int i = 0;
			while (i < list.Count)
			{
				T t = list[i];
				PropertyInfo property = t.GetType().GetProperty("enabled");
				bool flag = true;
				if (property != null && property.PropertyType == typeof(bool))
				{
					flag = (bool)property.GetValue(list[i], null);
				}
				if (!flag || !list[i].gameObject.activeSelf)
				{
					// Removing shifts the next element into i, so the loop stays on i.
					list.RemoveAt(i);
					continue;
				}
				i++;
			}
			return list;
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
