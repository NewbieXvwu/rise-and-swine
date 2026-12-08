using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace RiseAndSwine.Modding
{
	/// <summary>
	/// Runs automatic playback in the same player-loop phase as the legacy
	/// Animation component (PreLateUpdate.LegacyAnimationUpdate), so a clip
	/// event cannot deactivate an object before this frame's Update has run.
	/// Sample() stays synchronous and does not use this system.
	/// </summary>
	internal static class AnimationPlaybackPlayerLoop
	{
		internal static void Register(AnimationPlayback playback)
		{
			if (!playback)
			{
				return;
			}
			if (!s_Active.Contains(playback))
			{
				s_Active.Add(playback);
			}
			Install();
		}

		internal static void Unregister(AnimationPlayback playback)
		{
			s_Active.Remove(playback);
		}

		/// <summary>
		/// A replay harness can snapshot the player loop, let a component install
		/// this system, and then restore the snapshot, dropping the system while
		/// the component stays enabled. Update calls this cheap guard (at most
		/// once a frame) and Play calls Register, so the system comes back.
		/// </summary>
		internal static void EnsureInstalled(AnimationPlayback playback)
		{
			if (!playback || s_Installed)
			{
				return;
			}
			if (!HasSystem(PlayerLoop.GetCurrentPlayerLoop()))
			{
				Register(playback);
			}
		}

		/// <summary>
		/// Re-read the real player loop after an external restore. The replay
		/// harness snapshots the loop and later puts it back; the installed flag
		/// cannot see that replacement by itself.
		/// </summary>
		internal static void RefreshInstallation()
		{
			s_Installed = HasSystem(PlayerLoop.GetCurrentPlayerLoop());
		}

		private static void Install()
		{
			if (s_Installed)
			{
				return;
			}
			PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
			if (HasSystem(loop))
			{
				s_Installed = true;
				return;
			}
			RemoveFrom(ref loop);
			if (!InsertIntoPreLateUpdate(ref loop))
			{
				// No PreLateUpdate list: fall back to the root so playback still runs.
				var root = new List<PlayerLoopSystem>(loop.subSystemList ?? Array.Empty<PlayerLoopSystem>());
				root.Add(CreateSystem());
				loop.subSystemList = root.ToArray();
			}
			PlayerLoop.SetPlayerLoop(loop);
			s_Installed = true;
		}

		private static bool InsertIntoPreLateUpdate(ref PlayerLoopSystem loop)
		{
			if (loop.subSystemList == null)
			{
				return false;
			}
			for (int i = 0; i < loop.subSystemList.Length; i++)
			{
				if (loop.subSystemList[i].type != typeof(PreLateUpdate))
				{
					continue;
				}
				PlayerLoopSystem system = loop.subSystemList[i];
				var children = new List<PlayerLoopSystem>(system.subSystemList ?? Array.Empty<PlayerLoopSystem>());
				int index = children.FindIndex(child => child.type == typeof(PreLateUpdate.LegacyAnimationUpdate));
				if (index < 0)
				{
					index = children.Count - 1;
				}
				children.Insert(index + 1, CreateSystem());
				system.subSystemList = children.ToArray();
				loop.subSystemList[i] = system;
				return true;
			}
			return false;
		}

		private static bool HasSystem(PlayerLoopSystem loop)
		{
			if (loop.type == typeof(AnimationPlaybackPlayerLoop))
			{
				return true;
			}
			if (loop.subSystemList == null)
			{
				return false;
			}
			foreach (PlayerLoopSystem child in loop.subSystemList)
			{
				if (HasSystem(child))
				{
					return true;
				}
			}
			return false;
		}

		private static PlayerLoopSystem CreateSystem()
		{
			return new PlayerLoopSystem
			{
				type = typeof(AnimationPlaybackPlayerLoop),
				updateDelegate = Tick,
			};
		}

		private static bool RemoveFrom(ref PlayerLoopSystem loop)
		{
			if (loop.subSystemList == null)
			{
				return false;
			}
			bool found = false;
			for (int i = 0; i < loop.subSystemList.Length; i++)
			{
				PlayerLoopSystem system = loop.subSystemList[i];
				if (system.type == typeof(PreLateUpdate) && system.subSystemList != null)
				{
					var children = new List<PlayerLoopSystem>(system.subSystemList);
					int removed = children.RemoveAll(child => child.type == typeof(AnimationPlaybackPlayerLoop));
					if (removed > 0)
					{
						system.subSystemList = children.ToArray();
						loop.subSystemList[i] = system;
						found = true;
					}
				}
				else if (system.type == typeof(AnimationPlaybackPlayerLoop))
				{
					var children = new List<PlayerLoopSystem>(loop.subSystemList);
					children.RemoveAll(child => child.type == typeof(AnimationPlaybackPlayerLoop));
					loop.subSystemList = children.ToArray();
					found = true;
					break;
				}
			}
			return found;
		}

		private static void Uninstall()
		{
			if (!s_Installed)
			{
				return;
			}
			PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
			RemoveFrom(ref loop);
			PlayerLoop.SetPlayerLoop(loop);
			s_Installed = false;
		}

		private static void Tick()
		{
			int count = s_Active.Count;
			if (count == 0)
			{
				return;
			}
			if (s_Snapshot.Length < count)
			{
				s_Snapshot = new AnimationPlayback[Mathf.NextPowerOfTwo(count)];
			}
			s_Active.CopyTo(s_Snapshot, 0);
			float delta = Time.deltaTime;
			try
			{
				for (int i = 0; i < count; i++)
				{
					AnimationPlayback playback = s_Snapshot[i];
					if (!playback || !playback.isActiveAndEnabled || playback.Clock != PlaybackClock.Normal)
					{
						continue;
					}
					playback.TickFromPlayerLoop(delta);
					if (!playback.HasWork)
					{
						s_Active.Remove(playback);
					}
				}
			}
			finally
			{
				Array.Clear(s_Snapshot, 0, count);
			}
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_Installed = false;
			s_Active.Clear();
			s_Snapshot = Array.Empty<AnimationPlayback>();
			Application.quitting -= Uninstall;
			Application.quitting += Uninstall;
		}

#if UNITY_EDITOR
		[UnityEditor.InitializeOnLoadMethod]
		private static void HookEditorCleanup()
		{
			UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= Uninstall;
			UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Uninstall;
			UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
			UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
		}

		private static void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange state)
		{
			if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode)
			{
				Uninstall();
			}
		}
#endif

		private static readonly List<AnimationPlayback> s_Active = new List<AnimationPlayback>();

		private static AnimationPlayback[] s_Snapshot = Array.Empty<AnimationPlayback>();

		private static bool s_Installed;
	}
}
