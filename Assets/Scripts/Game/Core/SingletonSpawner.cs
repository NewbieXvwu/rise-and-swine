using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>Creates the game's persistent singleton objects once, from whichever scene starts first, and sets the frame rate policy.</summary>
	public class SingletonSpawner : MonoBehaviour
	{
		// Phones run at this frame rate; desktops leave it to VSync.
		private const int MobileFrameRate = 60;

		public static bool SpawnDone
		{
			get
			{
				return spawnDone;
			}
		}

		private void Awake()
		{
			Initialize();
		}

		private void Initialize()
		{
			if (spawnDone)
			{
				return;
			}
			// Desktop: no hard 60 fps cap, VSync follows the display (120 Hz ProMotion
			// etc.). Mobile keeps 60 until DesktopGraphicsPipeline applies the panel's
			// refresh rate (-1 would mean the platform default, often 30 fps).
			Application.targetFrameRate = (!DeviceInfo.IsDesktop) ? MobileFrameRate : -1;
			if (DeviceInfo.IsDesktop)
			{
				// Do not keep rendering at full speed while the window is in the background.
				Application.runInBackground = false;
			}
			foreach (GameObject gameObject in m_commonSingletons)
			{
				// Find or make: a singleton that already exists is not spawned again.
				if (!GameObject.Find(gameObject.name))
				{
					GameObject singletonInstance = Instantiate<GameObject>(gameObject);
					singletonInstance.name = gameObject.name;
					singletonInstance.SetActive(true);
				}
			}
			spawnDone = true;
		}

		private void OnEnable()
		{
		}

		[SerializeField]
		private List<GameObject> m_commonSingletons;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			spawnDone = false;
		}

		private static bool spawnDone;
	}
}
