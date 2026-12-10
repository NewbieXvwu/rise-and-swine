using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.TestTools;

/// <summary>Checks that AnimationPlayback plays, cross-fades, stops, samples and fires events as the legacy Animation did.</summary>
public sealed class AnimationPlaybackParityTests
{
	private const float Delta = 1f / 60f;

		// Each test clip moves the root's x linearly: "clip" and "a" from 0 to
		// ClipEndX, "b" from SecondClipStartX to SecondClipEndX, so the pose shows
		// which clip plays and how far.
		private const float ClipEndX = 10f;

		private const float SecondClipStartX = 100f;

		private const float SecondClipEndX = 200f;

		// MakeClip's events sit at the start, a quarter, the middle and the end.
		private const float QuarterOfClip = 0.25f;

		// Lengths of the clips that must not finish (PlayerLoopRestore) and that end
		// on an event (ReplayFromLastFrame), in seconds.
		private const float LongClipLength = 10f;

		private const float EndEventClipLength = 2f;

		// Frames to run at 60 fps: a little past one 1 s clip, past a 1 s Once clip,
		// and past two seconds of a loop or of the 2 s clip.
		private const int OneClipFrames = 70;

		private const int OnceFrames = 80;

		private const int TwoSecondFrames = 130;

		// Frames before a cross-fade or a switch, while one runs, and after a stop.
		private const int LeadInFrames = 10;

		private const int CrossFadeFrames = 50;

		private const int ReturnFadeFrames = 20;

		private const int SettleFrames = 5;

		// Frames before the player-loop snapshot.
		private const int SnapshotFrames = 3;

		private const float ReturnFadeSeconds = 0.2f;

		private const float ManualSampleTime = 0.6f;

		// Float noise only: event times, a sampled pose, a stopped cursor.
		private const float ExactTolerance = 1e-4f;

		// How closely the legacy and modern traces must agree: state time at an
		// event, by default and where timing is looser (loops, reverse play);
		// pose, weight and time per frame.
		private const float DefaultStateTolerance = 3e-3f;

		private const float LooseStateTolerance = 0.02f;

		private const float CrossFadePoseTolerance = 0.05f;

		private const float CrossFadeWeightTolerance = 0.03f;

		private const float FinalWeightTolerance = 0.02f;

		private const float FinalPoseTolerance = 0.01f;

		private const float TailPoseTolerance = 0.02f;

		private const float FrameWeightTolerance = 0.06f;

		private const float FramePoseTolerance = 1e-3f;

		private const float LoopPoseTolerance = 0.01f;

		private const float ReversePoseTolerance = 0.02f;

		private const float FrameTimeTolerance = 0.02f;

		// A comparison must cover at least this many frames, or tail frames.
		private const int MinComparedFrames = 10;

		private const int MinTailFrames = 3;

		// The interruption test compares the last InterruptionTailFrames frames, where
		// a stop mid-fade leaves the pose further apart.
		private const int InterruptionTailFrames = 8;

		private const float InterruptionPoseTolerance = 0.2f;

		// ReverseAcrossSeveralLoops: one 3 s step (with the delta cap raised) from
		// 3.8 s back to 0.8 s on a 1 s loop passes the start event three times.
		private const float RaisedMaximumDelta = 10f;

		private const float ReverseStep = 3f;

		private const float ReverseStartTime = 3.8f;

		private const int ReverseLoopHits = 3;

	private sealed class FrameRecord
	{
		public int Frame;

		public float Time;

		public float Normalized;

		public bool Enabled;

		public bool Playing;

		public float X;

		public float[] Weights;
	}

	private sealed class EventRecord
	{
		public string Name;

		public float EventTime;

		public float StateTime;

		public int Frame;
	}

	private sealed class Trace
	{
		public readonly List<FrameRecord> Frames = new List<FrameRecord>();

		public readonly List<EventRecord> Events = new List<EventRecord>();

		public string Dump()
		{
			var text = new StringBuilder();
			foreach (FrameRecord frame in Frames)
			{
				text.AppendLine($"  f={frame.Frame} t={frame.Time:R} n={frame.Normalized:R} e={frame.Enabled} p={frame.Playing} x={frame.X:R} w={string.Join("/", frame.Weights)}");
			}
			foreach (EventRecord evt in Events)
			{
				text.AppendLine($"  event {evt.Name}@{evt.EventTime:R} state={evt.StateTime:R} frame={evt.Frame}");
			}
			return text.ToString();
		}
	}

	private sealed class Rig
	{
		public GameObject Root;

		public Animation Legacy;

		public AnimationPlayback Playback;

		public Trace Trace = new Trace();

		public string[] States;

		public float StateTime(string name)
		{
			if (Legacy)
			{
				return Legacy[name].time;
			}
			return Playback[name].Time;
		}

		public float StateWeight(string name)
		{
			if (Legacy)
			{
				return Legacy[name].weight;
			}
			return Playback[name].Weight;
		}

		public bool StateEnabled(string name)
		{
			if (Legacy)
			{
				return Legacy[name].enabled;
			}
			return Playback[name].Enabled;
		}

		public void Play(string name)
		{
			if (Legacy)
			{
				Legacy.Play(name);
			}
			else
			{
				Playback.Play(name);
			}
		}

		public void CrossFade(string name, float fade)
		{
			if (Legacy)
			{
				Legacy.CrossFade(name, fade);
			}
			else
			{
				Playback.CrossFade(name, fade);
			}
		}

		public void Stop()
		{
			if (Legacy)
			{
				Legacy.Stop();
			}
			else
			{
				Playback.Stop();
			}
		}

		public void Sample()
		{
			if (Legacy)
			{
				Legacy.Sample();
			}
			else
			{
				Playback.Sample();
			}
		}

		public void RecordFrame()
		{
			var frame = new FrameRecord
			{
				Frame = Time.frameCount,
				X = Root.transform.localPosition.x,
				Weights = new float[States.Length],
			};
			if (Legacy)
			{
				AnimationState state = Legacy[States[0]];
				frame.Time = state.time;
				frame.Normalized = state.normalizedTime;
				frame.Enabled = state.enabled;
				frame.Playing = Legacy.isPlaying;
			}
			else
			{
				PlaybackState state = Playback[States[0]];
				frame.Time = state.Time;
				frame.Normalized = state.NormalizedTime;
				frame.Enabled = state.Enabled;
				frame.Playing = Playback.IsPlaying;
			}
			for (int i = 0; i < States.Length; i++)
			{
				frame.Weights[i] = StateWeight(States[i]);
			}
			Trace.Frames.Add(frame);
		}
	}

	private sealed class Receiver : MonoBehaviour
	{
		public Rig Rig;

		public void Hit(AnimationEvent evt)
		{
			Rig.Trace.Events.Add(new EventRecord
			{
				Name = evt.functionName,
				EventTime = evt.time,
				StateTime = Rig.StateTime(Rig.States[0]),
				Frame = Time.frameCount,
			});
		}

		public void Finish()
		{
			Rig.Trace.Events.Add(new EventRecord
			{
				Name = "Finish",
				EventTime = 0f,
				StateTime = Rig.StateTime(Rig.States[0]),
				Frame = Time.frameCount,
			});
		}
	}

	private sealed class Recorder : MonoBehaviour
	{
		public Rig Rig;

		private void LateUpdate()
		{
			Rig.RecordFrame();
		}
	}

	private static AnimationClip MakeClip(string name, bool legacy, WrapMode wrap, float length, float from, float to, bool events)
	{
		var clip = new AnimationClip { name = name, legacy = legacy, wrapMode = wrap };
		clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, from, length, to));
		if (events)
		{
			AddEvent(clip, 0f, "t0");
			AddEvent(clip, length * QuarterOfClip, "t25");
			AddEvent(clip, length * 0.5f, "t50");
			AddEvent(clip, length, "t100");
		}
		return clip;
	}

	private static void AddEvent(AnimationClip clip, float time, string label)
	{
		clip.AddEvent(new AnimationEvent { time = time, functionName = "Hit", stringParameter = label });
	}

	private static Rig MakeRig(string name, bool legacy, params AnimationClip[] clips)
	{
		var root = new GameObject(name);
		var rig = new Rig
		{
			Root = root,
			States = new string[clips.Length],
		};
		for (int i = 0; i < clips.Length; i++)
		{
			rig.States[i] = clips[i].name;
		}
		root.AddComponent<Receiver>().Rig = rig;
		root.AddComponent<Recorder>().Rig = rig;
		if (legacy)
		{
			rig.Legacy = root.AddComponent<Animation>();
			foreach (AnimationClip clip in clips)
			{
				rig.Legacy.AddClip(clip, clip.name);
			}
			rig.Legacy.clip = clips[0];
		}
		else
		{
			rig.Playback = root.AddComponent<AnimationPlayback>();
			foreach (AnimationClip clip in clips)
			{
				rig.Playback.AddClip(clip, clip.name);
			}
			rig.Playback.Clip = clips[0];
			rig.Playback.EventFired += (state, evt) =>
			{
				rig.Trace.Events.Add(new EventRecord
				{
					Name = "typed:" + evt.FunctionName,
					EventTime = evt.Time,
					StateTime = state.Time,
					Frame = Time.frameCount,
				});
			};
		}
		return rig;
	}

	private static void Destroy(Rig rig)
	{
		if (rig.Root)
		{
			UnityEngine.Object.Destroy(rig.Root);
		}
	}

	private static string EventDump(Trace trace)
	{
		var text = new StringBuilder();
		foreach (EventRecord evt in trace.Events)
		{
			if (!evt.Name.StartsWith("typed:", StringComparison.Ordinal))
			{
				text.AppendLine($"  {evt.Name}@{evt.EventTime:R} state={evt.StateTime:R} frame={evt.Frame}");
			}
		}
		return text.ToString();
	}

	private static void AssertEventsMatch(Trace legacy, Trace modern, string context, float stateTolerance = DefaultStateTolerance)
	{
		var legacyEvents = legacy.Events.FindAll(e => !e.Name.StartsWith("typed:", StringComparison.Ordinal));
		var modernEvents = modern.Events.FindAll(e => !e.Name.StartsWith("typed:", StringComparison.Ordinal));
		Assert.AreEqual(legacyEvents.Count, modernEvents.Count, context + "\nlegacy:\n" + EventDump(legacy) + "\nmodern:\n" + EventDump(modern));
		for (int i = 0; i < legacyEvents.Count; i++)
		{
			Assert.AreEqual(legacyEvents[i].Name, modernEvents[i].Name, context + " event name at " + i + "\nlegacy:\n" + EventDump(legacy) + "\nmodern:\n" + EventDump(modern));
			Assert.AreEqual(legacyEvents[i].EventTime, modernEvents[i].EventTime, ExactTolerance, context + " event time at " + i);
			Assert.AreEqual(legacyEvents[i].Frame, modernEvents[i].Frame, context + " event frame at " + i + "\nlegacy:\n" + EventDump(legacy) + "\nmodern:\n" + EventDump(modern));
			Assert.AreEqual(legacyEvents[i].StateTime, modernEvents[i].StateTime, stateTolerance, context + " state time at " + i + "\nlegacy:\n" + EventDump(legacy) + "\nmodern:\n" + EventDump(modern));
		}
		foreach (EventRecord typed in modern.Events.FindAll(e => e.Name.StartsWith("typed:", StringComparison.Ordinal)))
		{
			string name = typed.Name.Substring("typed:".Length);
			Assert.IsTrue(legacyEvents.Exists(e => e.Name == name && Mathf.Abs(e.EventTime - typed.EventTime) < ExactTolerance && e.Frame == typed.Frame), context + " typed event " + name);
		}
	}

	private static FrameRecord Closest(Trace trace, float time)
	{
		FrameRecord best = null;
		float bestDistance = float.MaxValue;
		foreach (FrameRecord frame in trace.Frames)
		{
			float distance = Mathf.Abs(frame.Time - time);
			if (distance < bestDistance)
			{
				bestDistance = distance;
				best = frame;
			}
		}
		return best;
	}

	private static Dictionary<int, FrameRecord> ByFrame(Trace trace)
	{
		var map = new Dictionary<int, FrameRecord>();
		foreach (FrameRecord frame in trace.Frames)
		{
			map[frame.Frame] = frame;
		}
		return map;
	}

	private static void AssertCrossFade(Trace legacy, Trace modern, string context)
	{
		Dictionary<int, FrameRecord> legacyByFrame = ByFrame(legacy);
		int compared = 0;
		foreach (FrameRecord modernFrame in modern.Frames)
		{
			if (!legacyByFrame.TryGetValue(modernFrame.Frame, out FrameRecord legacyFrame))
			{
				continue;
			}
			Assert.AreEqual(legacyFrame.Playing, modernFrame.Playing, context + " playing at " + modernFrame.Frame);
			Assert.AreEqual(legacyFrame.X, modernFrame.X, CrossFadePoseTolerance, context + " pose at " + modernFrame.Frame + "\nlegacy:\n" + legacy.Dump() + "\nmodern:\n" + modern.Dump());
			for (int j = 0; j < modernFrame.Weights.Length; j++)
			{
				Assert.AreEqual(legacyFrame.Weights[j], modernFrame.Weights[j], CrossFadeWeightTolerance, context + " weight " + j + " at " + modernFrame.Frame);
			}
			compared++;
		}
		Assert.Greater(compared, MinComparedFrames, context + " frames compared");
		FrameRecord lastModern = modern.Frames[modern.Frames.Count - 1];
		FrameRecord lastLegacy = legacyByFrame[lastModern.Frame];
		for (int j = 0; j < lastModern.Weights.Length; j++)
		{
			Assert.AreEqual(lastLegacy.Weights[j], lastModern.Weights[j], FinalWeightTolerance, context + " final weight " + j);
		}
		Assert.AreEqual(lastLegacy.X, lastModern.X, FinalPoseTolerance, context + " final pose");
	}

	private static void AssertTailMatches(Trace legacy, Trace modern, string context, int tail, float poseTolerance = TailPoseTolerance)
	{
		Dictionary<int, FrameRecord> legacyByFrame = ByFrame(legacy);
		int compared = 0;
		for (int i = modern.Frames.Count - tail; i < modern.Frames.Count; i++)
		{
			FrameRecord modernFrame = modern.Frames[i];
			if (!legacyByFrame.TryGetValue(modernFrame.Frame, out FrameRecord legacyFrame))
			{
				continue;
			}
			Assert.AreEqual(legacyFrame.Enabled, modernFrame.Enabled, context + " enabled at " + modernFrame.Frame);
			Assert.AreEqual(legacyFrame.Playing, modernFrame.Playing, context + " playing at " + modernFrame.Frame);
			Assert.AreEqual(legacyFrame.X, modernFrame.X, poseTolerance, context + " pose at " + modernFrame.Frame + "\nlegacy:\n" + legacy.Dump() + "\nmodern:\n" + modern.Dump());
			for (int j = 0; j < modernFrame.Weights.Length; j++)
			{
				Assert.AreEqual(legacyFrame.Weights[j], modernFrame.Weights[j], CrossFadeWeightTolerance, context + " weight " + j + " at " + modernFrame.Frame);
			}
			compared++;
		}
		Assert.Greater(compared, MinTailFrames, context + " tail frames compared");
	}

	private static void AssertFramesMatch(Trace legacy, Trace modern, string context, int frameOffset = 0, float weightTolerance = FrameWeightTolerance, float poseTolerance = FramePoseTolerance)
	{
		Dictionary<int, FrameRecord> legacyByFrame = ByFrame(legacy);
		int compared = 0;
		foreach (FrameRecord frame in modern.Frames)
		{
			if (!legacyByFrame.TryGetValue(frame.Frame + frameOffset, out FrameRecord match))
			{
				continue;
			}
			Assert.Less(Mathf.Abs(match.Time - frame.Time), FrameTimeTolerance, context + " frame time " + frame.Time + "\nlegacy:\n" + legacy.Dump() + "\nmodern:\n" + modern.Dump());
			Assert.AreEqual(match.Enabled, frame.Enabled, context + " enabled at " + frame.Frame);
			Assert.AreEqual(match.Playing, frame.Playing, context + " playing at " + frame.Frame);
			Assert.AreEqual(match.X, frame.X, poseTolerance, context + " pose at " + frame.Frame + "\nlegacy:\n" + legacy.Dump() + "\nmodern:\n" + modern.Dump());
			for (int j = 0; j < frame.Weights.Length; j++)
			{
				Assert.AreEqual(match.Weights[j], frame.Weights[j], weightTolerance, context + " weight " + j + " at " + frame.Frame);
			}
			compared++;
		}
		Assert.Greater(compared, MinComparedFrames, context + " frames compared");
	}

	[UnityTest]
	public IEnumerator OnceMatchesLegacy()
	{
		Time.captureDeltaTime = Delta;
		Rig legacy = MakeRig("legacy", true, MakeClip("clip", true, WrapMode.Once, 1f, 0f, ClipEndX, true));
		Rig modern = MakeRig("modern", false, MakeClip("clip", false, WrapMode.Once, 1f, 0f, ClipEndX, true));
		legacy.Play("clip");
		modern.Play("clip");
		for (int i = 0; i < OnceFrames; i++)
		{
			yield return null;
		}
		AssertEventsMatch(legacy.Trace, modern.Trace, "Once");
		AssertFramesMatch(legacy.Trace, modern.Trace, "Once");
		Destroy(legacy);
		Destroy(modern);
		Time.captureDeltaTime = 0f;
	}

	[UnityTest]
	public IEnumerator LoopMatchesLegacy()
	{
		Time.captureDeltaTime = Delta;
		Rig legacy = MakeRig("legacy", true, MakeClip("clip", true, WrapMode.Loop, 1f, 0f, ClipEndX, true));
		Rig modern = MakeRig("modern", false, MakeClip("clip", false, WrapMode.Loop, 1f, 0f, ClipEndX, true));
		legacy.Play("clip");
		modern.Play("clip");
		for (int i = 0; i < TwoSecondFrames; i++)
		{
			yield return null;
		}
		AssertEventsMatch(legacy.Trace, modern.Trace, "Loop", LooseStateTolerance);
		AssertFramesMatch(legacy.Trace, modern.Trace, "Loop", 0, FrameWeightTolerance, LoopPoseTolerance);
		Destroy(legacy);
		Destroy(modern);
		Time.captureDeltaTime = 0f;
	}

	[UnityTest]
	public IEnumerator CrossFadeMatchesLegacy()
	{
		Time.captureDeltaTime = Delta;
		Rig legacy = MakeRig("legacy", true,
			MakeClip("a", true, WrapMode.Loop, 1f, 0f, ClipEndX, false),
			MakeClip("b", true, WrapMode.Loop, 1f, SecondClipStartX, SecondClipEndX, false));
		Rig modern = MakeRig("modern", false,
			MakeClip("a", false, WrapMode.Loop, 1f, 0f, ClipEndX, false),
			MakeClip("b", false, WrapMode.Loop, 1f, SecondClipStartX, SecondClipEndX, false));
		legacy.Play("a");
		modern.Play("a");
		for (int i = 0; i < LeadInFrames; i++)
		{
			yield return null;
		}
		legacy.CrossFade("b", 0.5f);
		modern.CrossFade("b", 0.5f);
		for (int i = 0; i < CrossFadeFrames; i++)
		{
			yield return null;
		}
		AssertCrossFade(legacy.Trace, modern.Trace, "CrossFade");
		Destroy(legacy);
		Destroy(modern);
		Time.captureDeltaTime = 0f;
	}

	[UnityTest]
	public IEnumerator ManualSampleMatchesLegacy()
	{
		Time.captureDeltaTime = Delta;
		Rig legacy = MakeRig("legacy", true, MakeClip("clip", true, WrapMode.Once, 1f, 0f, ClipEndX, true));
		Rig modern = MakeRig("modern", false, MakeClip("clip", false, WrapMode.Once, 1f, 0f, ClipEndX, true));
		legacy.Play("clip");
		modern.Play("clip");
		for (int i = 0; i < SettleFrames; i++)
		{
			yield return null;
		}
		legacy.Legacy["clip"].enabled = true;
		legacy.Legacy["clip"].time = ManualSampleTime;
		legacy.Legacy["clip"].weight = 1f;
		legacy.Sample();
		modern.Playback["clip"].Enabled = true;
		modern.Playback["clip"].Time = ManualSampleTime;
		modern.Playback["clip"].Weight = 1f;
		modern.Sample();
		Assert.AreEqual(legacy.Root.transform.localPosition.x, modern.Root.transform.localPosition.x, ExactTolerance, "manual sample pose");
		legacy.Stop();
		modern.Stop();
		Assert.AreEqual(legacy.Root.transform.localPosition.x, modern.Root.transform.localPosition.x, ExactTolerance, "stopped pose");
		Assert.AreEqual(legacy.Legacy["clip"].time, modern.Playback["clip"].Time, ExactTolerance, "stopped cursor");
		Destroy(legacy);
		Destroy(modern);
		Time.captureDeltaTime = 0f;
	}

	[UnityTest]
	public IEnumerator ReverseMatchesLegacy()
	{
		Time.captureDeltaTime = Delta;
		Rig legacy = MakeRig("legacy", true, MakeClip("clip", true, WrapMode.Once, 1f, 0f, ClipEndX, true));
		Rig modern = MakeRig("modern", false, MakeClip("clip", false, WrapMode.Once, 1f, 0f, ClipEndX, true));
		legacy.Play("clip");
		modern.Play("clip");
		legacy.Legacy["clip"].time = 1f;
		legacy.Legacy["clip"].speed = -1f;
		modern.Playback["clip"].Time = 1f;
		modern.Playback["clip"].Speed = -1f;
		legacy.Sample();
		modern.Sample();
		for (int i = 0; i < OneClipFrames; i++)
		{
			yield return null;
		}
		AssertEventsMatch(legacy.Trace, modern.Trace, "Reverse", LooseStateTolerance);
		AssertFramesMatch(legacy.Trace, modern.Trace, "Reverse", 0, FrameWeightTolerance, ReversePoseTolerance);
		Destroy(legacy);
		Destroy(modern);
		Time.captureDeltaTime = 0f;
	}

	[UnityTest]
	public IEnumerator InterruptionMatchesLegacy()
	{
		Time.captureDeltaTime = Delta;
		Rig legacy = MakeRig("legacy", true,
			MakeClip("a", true, WrapMode.Once, 1f, 0f, ClipEndX, true),
			MakeClip("b", true, WrapMode.Once, 1f, SecondClipStartX, SecondClipEndX, true));
		Rig modern = MakeRig("modern", false,
			MakeClip("a", false, WrapMode.Once, 1f, 0f, ClipEndX, true),
			MakeClip("b", false, WrapMode.Once, 1f, SecondClipStartX, SecondClipEndX, true));
		legacy.Play("a");
		modern.Play("a");
		for (int i = 0; i < LeadInFrames; i++)
		{
			yield return null;
		}
		legacy.Play("b");
		modern.Play("b");
		for (int i = 0; i < LeadInFrames; i++)
		{
			yield return null;
		}
		legacy.CrossFade("a", ReturnFadeSeconds);
		modern.CrossFade("a", ReturnFadeSeconds);
		for (int i = 0; i < ReturnFadeFrames; i++)
		{
			yield return null;
		}
		legacy.Stop();
		modern.Stop();
		for (int i = 0; i < SettleFrames; i++)
		{
			yield return null;
		}
		AssertEventsMatch(legacy.Trace, modern.Trace, "Interruption", LooseStateTolerance);
		AssertTailMatches(legacy.Trace, modern.Trace, "Interruption", InterruptionTailFrames, InterruptionPoseTolerance);
		Destroy(legacy);
		Destroy(modern);
		Time.captureDeltaTime = 0f;
	}

	[UnityTest]
	public IEnumerator PlayerLoopRestoreReinstallsAutomaticPlayback()
	{
		Time.captureDeltaTime = Delta;
		AnimationClip clip = MakeClip("clip", false, WrapMode.Once, LongClipLength, 0f, ClipEndX, false);
		Rig modern = MakeRig("modern", false, clip);
		modern.Play("clip");
		for (int i = 0; i < SnapshotFrames; i++)
		{
			yield return null;
		}
		float before = modern.StateTime("clip");
		PlayerLoopSystem original = PlayerLoop.GetCurrentPlayerLoop();
		Assert.IsTrue(HasPlaybackSystem(original), "the playback system must be installed before the snapshot");
		try
		{
			PlayerLoopSystem without = original;
			RemovePlaybackSystem(ref without);
			Assert.IsFalse(HasPlaybackSystem(without), "the snapshot must not contain the playback system");
			PlayerLoop.SetPlayerLoop(without);
			Type replayType = Type.GetType("RiseAndSwine.Core.PhysicsReplay, Assembly-CSharp");
			Assert.IsNotNull(replayType, "PhysicsReplay type");
			MethodInfo restore = replayType.GetMethod("RestorePlayerLoop", BindingFlags.Static | BindingFlags.NonPublic);
			Assert.IsNotNull(restore, "PhysicsReplay.RestorePlayerLoop");
			restore.Invoke(null, new object[] { without });
			for (int i = 0; i < SettleFrames; i++)
			{
				yield return null;
			}
			Assert.Greater(modern.StateTime("clip"), before, "automatic playback stopped after the player-loop snapshot was restored");
		}
		finally
		{
			PlayerLoop.SetPlayerLoop(original);
			Destroy(modern);
			Time.captureDeltaTime = 0f;
		}
	}

	[UnityTest]
	public IEnumerator ReverseAcrossSeveralLoopsFiresEveryEvent()
	{
		Time.captureDeltaTime = Delta;
		AnimationClip clip = MakeClip("clip", false, WrapMode.Loop, 1f, 0f, ClipEndX, false);
		AddEvent(clip, 0f, "zero");
		Rig modern = MakeRig("modern", false, clip);
		modern.Play("clip");
		for (int i = 0; i < 2; i++)
		{
			yield return null;
		}
		PlaybackState state = modern.Playback["clip"];
		float oldMaximum = Time.maximumDeltaTime;
		Time.maximumDeltaTime = RaisedMaximumDelta;
		Time.captureDeltaTime = ReverseStep;
		yield return null;
		state.Time = ReverseStartTime;
		state.Speed = -1f;
		modern.Trace.Events.Clear();
		yield return null;
		int hits = modern.Trace.Events.FindAll(evt => evt.Name == "Hit").Count;
		Assert.AreEqual(ReverseLoopHits, hits, "3.8 s -> 0.8 s on a 1 s loop must fire the event in loops 3, 2 and 1\n" + modern.Trace.Dump());
		Time.maximumDeltaTime = oldMaximum;
		Destroy(modern);
		Time.captureDeltaTime = 0f;
	}

	[UnityTest]
	public IEnumerator ReplayFromLastFrameEventClearsTheCompletionFlag()
	{
		Time.captureDeltaTime = Delta;
		AnimationClip clip = MakeClip("clip", false, WrapMode.Once, EndEventClipLength, 0f, ClipEndX, false);
		AddEvent(clip, EndEventClipLength, "end");
		Rig modern = MakeRig("modern", false, clip);
		bool replayed = false;
		modern.Playback.EventFired += (state, evt) =>
		{
			if (!replayed && evt.FunctionName == "Hit")
			{
				replayed = true;
				state.Time = 0f;
				modern.Playback.Play(state.Name);
			}
		};
		modern.Play("clip");
		for (int i = 0; i < TwoSecondFrames; i++)
		{
			yield return null;
		}
		Assert.IsTrue(replayed, "the last-frame event must fire");
		Assert.IsTrue(modern.Playback.IsPlayingClip("clip"), "the replayed state must not be stopped by the previous cycle's completion flag");
		Destroy(modern);
		Time.captureDeltaTime = 0f;
	}

	private static bool HasPlaybackSystem(PlayerLoopSystem loop)
	{
		if (loop.type != null && loop.type.FullName == "RiseAndSwine.Modding.AnimationPlaybackPlayerLoop")
		{
			return true;
		}
		if (loop.subSystemList == null)
		{
			return false;
		}
		foreach (PlayerLoopSystem child in loop.subSystemList)
		{
			if (HasPlaybackSystem(child))
			{
				return true;
			}
		}
		return false;
	}

	private static void RemovePlaybackSystem(ref PlayerLoopSystem loop)
	{
		if (loop.subSystemList == null)
		{
			return;
		}
		var children = new List<PlayerLoopSystem>();
		foreach (PlayerLoopSystem child in loop.subSystemList)
		{
			if (child.type != null && child.type.FullName == "RiseAndSwine.Modding.AnimationPlaybackPlayerLoop")
			{
				continue;
			}
			PlayerLoopSystem copy = child;
			RemovePlaybackSystem(ref copy);
			children.Add(copy);
		}
		loop.subSystemList = children.ToArray();
	}

	[UnityTest]
	public IEnumerator DynamicCompletionMatchesLegacy()
	{
		Time.captureDeltaTime = Delta;
		AnimationClip legacyClip = MakeClip("clip", true, WrapMode.Once, 1f, 0f, ClipEndX, false);
		AnimationClip modernClip = MakeClip("clip", false, WrapMode.Once, 1f, 0f, ClipEndX, false);
		Rig legacy = MakeRig("legacy", true, legacyClip);
		Rig modern = MakeRig("modern", false, modernClip);
		legacy.Play("clip");
		modern.Play("clip");
		for (int i = 0; i < SettleFrames; i++)
		{
			yield return null;
		}
		AddEvent(legacyClip, legacyClip.length, "t100");
		AddEvent(modernClip, modernClip.length, "t100");
		for (int i = 0; i < OneClipFrames; i++)
		{
			yield return null;
		}
		AssertEventsMatch(legacy.Trace, modern.Trace, "DynamicCompletion");
		Assert.Greater(legacy.Trace.Events.FindAll(e => !e.Name.StartsWith("typed:", StringComparison.Ordinal)).Count, 0, "legacy dynamic completion must fire");
		Assert.Greater(modern.Trace.Events.FindAll(e => !e.Name.StartsWith("typed:", StringComparison.Ordinal)).Count, 0, "modern dynamic completion must fire");
		Destroy(legacy);
		Destroy(modern);
		Time.captureDeltaTime = 0f;
	}
}
