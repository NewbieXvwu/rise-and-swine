using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.Tests.PlayModeSmoke
{
	/// <summary>Checks SpineCompactPlayback in Play mode.</summary>
	// Play mode behaviour of SpineCompactPlayback that the Editor parity probe
	// (SpineBakeParity, which compares it with the Spine runtime callback for
	// callback) cannot see: Awake and Update driven by Unity, the scaled and
	// real-time clocks, and which slots a player and a nested player draw.
	[PrebuildSetup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
	[PostBuildCleanup(typeof(RiseAndSwine.PlayModeSmokeTests.PlayModeSmokeAutomationSetup))]
	public sealed class SpineCompactPlaybackBatchTests
	{
		private static readonly Type ClipType = Type.GetType("RiseAndSwine.SpineBake.SpineCompactClipData, Assembly-CSharp", true);
		private static readonly Type FormatType = Type.GetType("RiseAndSwine.SpineBake.SpineCompactFormat, Assembly-CSharp", true);
		private static readonly Type PlaybackType = Type.GetType("RiseAndSwine.SpineBake.SpineCompactPlayback, Assembly-CSharp", true);
		private static readonly Type BakedType = Type.GetType("RiseAndSwine.SpineBake.SpineBakedRenderer, Assembly-CSharp", true);
		private static readonly Type GameTimeType = Type.GetType("RiseAndSwine.Core.GameTime, Assembly-CSharp", true);

		private static object Clip(string name, float duration)
		{
			object clip = Activator.CreateInstance(ClipType);
			ClipType.GetField("Name").SetValue(clip, name);
			ClipType.GetField("Duration").SetValue(clip, duration);
			foreach (FieldInfo info in new[] { ClipType.GetField("Setup"), ClipType.GetField("Bones"), ClipType.GetField("Followers"), ClipType.GetField("Slots"), ClipType.GetField("Colors"), ClipType.GetField("FollowerSetup"), ClipType.GetField("CurveCatalog"), ClipType.GetField("Geometry"), ClipType.GetField("Events") })
			{
				info.SetValue(clip, Array.CreateInstance(info.FieldType.GetElementType(), 0));
			}
			return clip;
		}

		private static byte[] Pack(params object[] clips)
		{
			Array array = Array.CreateInstance(ClipType, clips.Length);
			for (int i = 0; i < clips.Length; i++)
			{
				array.SetValue(clips[i], i);
			}
			return (byte[])FormatType.GetMethod("Pack", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { array });
		}

		/// <summary>Adds a player to an inactive object, so Awake runs once it is configured.</summary>
		private static Component Player(GameObject owner, byte[] data, string initial, bool loop, bool realtime)
		{
			bool active = owner.activeSelf;
			owner.SetActive(false);
			Component playback = owner.AddComponent(PlaybackType);
			PlaybackType.GetMethod("Configure", new[] { typeof(byte[]), typeof(string), typeof(bool) }).Invoke(playback, new object[] { data, initial, loop });
			Type source = PlaybackType.GetNestedType("TimeSource");
			PlaybackType.GetMethod("SetTimeSource").Invoke(playback, new[] { Enum.Parse(source, realtime ? "RealTime" : "Scaled") });
			owner.SetActive(active);
			return playback;
		}

		private static object State(Component playback) => PlaybackType.GetProperty("State").GetValue(playback);

		private static object Current(Component playback)
		{
			object state = State(playback);
			return state.GetType().GetMethod("GetCurrent").Invoke(state, new object[] { 0 });
		}

		private static float EntryTime(object entry) => (float)entry.GetType().GetProperty("Time").GetValue(entry);

		private static float EntryLastTime(object entry) => (float)entry.GetType().GetProperty("LastTime").GetValue(entry);

		private static void SetRealTimeDelta(float delta)
		{
			GameTimeType.GetField("m_realTimeDelta", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, delta);
		}

		[Test]
		public void AwakeStartsTheInitialAnimationAtTimeZero()
		{
			var owner = new GameObject("InitialPlayer");
			try
			{
				Component playback = Player(owner, Pack(Clip("Idle", 2f)), "Idle", true, false);
				object entry = Current(playback);
				Assert.That(entry, Is.Not.Null, "Awake did not set the initial animation");
				Assert.That(entry.ToString(), Is.EqualTo("Idle"));
				// SkeletonAnimation.Initialize runs Update(0) after SetAnimation.
				Assert.That(EntryLastTime(entry), Is.EqualTo(0f));
			}
			finally
			{
				UnityEngine.Object.Destroy(owner);
			}
		}

		[Test]
		public void AnEmptyInitialAnimationLeavesTheTrackEmpty()
		{
			var owner = new GameObject("EmptyPlayer");
			try
			{
				Component playback = Player(owner, Pack(Clip("Idle", 2f)), string.Empty, false, false);
				Assert.That(State(playback), Is.Not.Null);
				Assert.That(Current(playback), Is.Null);
			}
			finally
			{
				UnityEngine.Object.Destroy(owner);
			}
		}

		[UnityTest]
		public IEnumerator RealTimeClockAdvancesWithTimeScaleZero()
		{
			float previous = Time.timeScale;
			var realtimeOwner = new GameObject("RealtimePlayer");
			var scaledOwner = new GameObject("ScaledPlayer");
			try
			{
				Component realtime = Player(realtimeOwner, Pack(Clip("Idle", 2f)), "Idle", true, true);
				Component scaled = Player(scaledOwner, Pack(Clip("Idle", 2f)), "Idle", true, false);
				// Game objects left by earlier tests in this Play session may set the
				// time scale during a frame, so judge only frames that ran stopped.
				int stopped = 0;
				for (int i = 0; i < 30 && stopped < 3; i++)
				{
					float realtimeBefore = EntryTime(Current(realtime));
					float scaledBefore = EntryTime(Current(scaled));
					Time.timeScale = 0f;
					SetRealTimeDelta(0.05f);
					yield return null;
					if (Time.deltaTime != 0f)
					{
						continue;
					}
					stopped++;
					Assert.That(EntryTime(Current(realtime)), Is.GreaterThan(realtimeBefore), "the real-time player did not advance");
					Assert.That(EntryTime(Current(scaled)), Is.EqualTo(scaledBefore), "the scaled player advanced");
				}
				Assert.That(stopped, Is.GreaterThan(0), "no frame ran with time stopped");
			}
			finally
			{
				Time.timeScale = previous;
				UnityEngine.Object.Destroy(realtimeOwner);
				UnityEngine.Object.Destroy(scaledOwner);
			}
		}

		[UnityTest]
		public IEnumerator EachPlayerDrawsOnlyItsOwnSlots()
		{
			var parent = new GameObject("ParentPlayer");
			try
			{
				Slot(parent.transform, "ParentSlot");
				Slot(parent.transform, "ParentSlot2");
				var parentBone = new GameObject("NestedPlayer");
				parentBone.transform.SetParent(parent.transform, false);
				var child = new GameObject("NestedPlayer");
				child.transform.SetParent(parent.transform, false);
				Slot(child.transform, "NestedSlot");
				Player(child, Pack(QuadClip("Child")), "Child", true, false);
				object parentClip = QuadClip("Parent");
				FieldInfo setupField = ClipType.GetField("Setup");
				Type setupType = setupField.FieldType.GetElementType();
				object setup = Activator.CreateInstance(setupType);
				setupType.GetField("Path").SetValue(setup, parentBone.name);
				setupType.GetField("Position").SetValue(setup, Vector3.right);
				setupType.GetField("Scale").SetValue(setup, Vector3.one);
				setupType.GetField("InheritRotation").SetValue(setup, true);
				setupType.GetField("InheritScale").SetValue(setup, true);
				Array bones = Array.CreateInstance(setupType, 1);
				bones.SetValue(setup, 0);
				setupField.SetValue(parentClip, bones);
				Player(parent, Pack(parentClip), "Parent", true, false);
				yield return null;
				Assert.That(parentBone.transform.localPosition, Is.EqualTo(Vector3.right));
				Assert.That(child.transform.localPosition, Is.EqualTo(Vector3.zero));
				Assert.That(parent.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.EqualTo(8), "the parent draws its two slots");
				Assert.That(child.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.EqualTo(4), "the nested player draws its own slot");
				parent.GetComponent<MeshRenderer>().enabled = false;
				Assert.That(child.GetComponent<MeshRenderer>().enabled, Is.True, "hiding the parent's renderer leaves the nested one");
			}
			finally
			{
				UnityEngine.Object.Destroy(parent);
			}
		}

		private static void Slot(Transform parent, string name)
		{
			var slot = new GameObject(name);
			slot.transform.SetParent(parent, false);
			Component baked = slot.AddComponent(BakedType);
			BakedType.GetField("AttachmentName").SetValue(baked, "a");
			BakedType.GetField("SlotIndex").SetValue(baked, parent.childCount - 1);
		}

		/// <summary>A clip whose geometry has one unit quad, so slots can be drawn.</summary>
		private static object QuadClip(string name)
		{
			object clip = Clip(name, 1f);
			Type geometryType = Type.GetType("RiseAndSwine.SpineBake.SpineCompactGeometry, Assembly-CSharp", true);
			object geometry = Activator.CreateInstance(geometryType);
			geometryType.GetField("Vertices").SetValue(geometry, new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) });
			geometryType.GetField("UVs").SetValue(geometry, new[] { Vector2.zero, Vector2.up, Vector2.right, Vector2.one });
			Array array = Array.CreateInstance(geometryType, 1);
			array.SetValue(geometry, 0);
			ClipType.GetField("Geometry").SetValue(clip, array);
			return clip;
		}
	}
}
