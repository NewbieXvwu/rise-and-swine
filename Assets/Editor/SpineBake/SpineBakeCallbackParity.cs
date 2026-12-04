using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Reflection;
using System.Text;
using Spine;
using Spine.Unity;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Drives a live SkeletonAnimation (the Spine 3.4 runtime) and a baked
/// SpineCompactPlayback with the same commands and frame steps, and requires
/// the same Start/End/Complete/Event callbacks (state and entry level, in the
/// same order and frame), the same track entries (time, lastTime, mix and the
/// queued chain, bit for bit) and the same pose after every frame. Every clip
/// of every batch 1 rig is played once and looping, from Awake and from
/// SetAnimation; the queue, mix, clear, multi-track, time-scale and
/// callback re-entrancy scenarios come from the review of the compact player.
/// </summary>
internal static class SpineBakeCallbackParity
{
	private abstract class Side
	{
		public readonly List<string> Log = new List<string>();

		public int Frame;

		/// <summary>Scenario reactions, called after the callback is logged.</summary>
		public Action<Side, int> OnStart;
		public Action<Side, int> OnEnd;
		public Action<Side, int, int> OnComplete;
		public Action<Side, int, string> OnEvent;

		public abstract void SetAnimation(int track, string name, bool loop);
		public abstract void AddAnimation(int track, string name, bool loop, float delay);
		public abstract void ClearTrack(int track);
		public abstract void ClearTracks();
		public abstract void SetStateTimeScale(float scale);
		public abstract void SetComponentTimeScale(float scale);
		public abstract void SetEntryTimeScale(int track, float scale);
		public abstract void SetMix(string from, string to, float duration);
		public abstract void Update(float delta);
		public abstract string Tracks();
		public abstract string StateName();
	}

	private static class Fields
	{
		private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
		public static readonly FieldInfo SpineNext = Found(typeof(TrackEntry).GetField("next", Private));
		public static readonly FieldInfo SpinePrevious = Found(typeof(TrackEntry).GetField("previous", Private));
		public static readonly FieldInfo SpineMixTime = Found(typeof(TrackEntry).GetField("mixTime", Private));
		public static readonly FieldInfo SpineMixDuration = Found(typeof(TrackEntry).GetField("mixDuration", Private));
		public static readonly FieldInfo CompactNext = Found(typeof(SpineCompactTrackEntry).GetField("next", Private));
		public static readonly FieldInfo CompactPrevious = Found(typeof(SpineCompactTrackEntry).GetField("previous", Private));
		public static readonly FieldInfo CompactMixTime = Found(typeof(SpineCompactTrackEntry).GetField("mixTime", Private));
		public static readonly FieldInfo CompactMixDuration = Found(typeof(SpineCompactTrackEntry).GetField("mixDuration", Private));
		public static readonly FieldInfo AnimationName = Found(typeof(SkeletonAnimation).GetField("_animationName", Private));

		private static FieldInfo Found(FieldInfo field)
		{
			return field ?? throw new MissingFieldException("A TrackEntry or SkeletonAnimation field the parity harness reads is gone.");
		}
	}

	private static string F(float value) => value.ToString("R", CultureInfo.InvariantCulture);

	private static string Entry(string name, float time, float lastTime, float endTime, float delay, bool loop, float timeScale, float mix, float mixTime, float mixDuration)
	{
		return string.Format(CultureInfo.InvariantCulture, "{0} t={1} last={2} end={3} delay={4} loop={5} scale={6} mix={7} mixTime={8}/{9}", name, F(time), F(lastTime), F(endTime), F(delay), loop, F(timeScale), F(mix), F(mixTime), F(mixDuration));
	}

	private sealed class LiveSide : Side
	{
		public readonly SkeletonAnimation Animation;

		public LiveSide(GameObject owner, SkeletonDataAsset data, SpineCompactPlayback baked, string initial, bool loop)
		{
			Animation = owner.AddComponent<SkeletonAnimation>();
			Animation.skeletonDataAsset = data;
			Animation.initialSkinName = baked.InitialSkinName;
			Fields.AnimationName.SetValue(Animation, initial);
			Animation.loop = loop;
			Animation.Initialize(false);
			if (baked != null && baked.GetComponentsInChildren<SpineCompactBoneOverride>(true).Length > 0)
			{
				SpineBakeParity.AttachFollowers(owner, Animation, baked, out _);
			}
			Spine.AnimationState state = Animation.state;
			state.Start += (s, track) => { Log.Add(Frame + " start " + track + " " + s); OnStart?.Invoke(this, track); };
			state.End += (s, track) => { Log.Add(Frame + " end " + track + " " + s); OnEnd?.Invoke(this, track); };
			state.Complete += (s, track, count) => { Log.Add(Frame + " complete " + track + " " + s + " x" + count); OnComplete?.Invoke(this, track, count); };
			state.Event += (s, track, e) => { Log.Add(Frame + " event " + track + " " + e.Data.Name + " " + e.Int + " " + F(e.Float) + " " + (e.String ?? "<null>")); OnEvent?.Invoke(this, track, e.Data.Name); };
		}

		private void Watch(TrackEntry entry)
		{
			string name = entry.ToString();
			entry.Start += (s, track) => Log.Add(Frame + " entry-start " + track + " " + name);
			entry.End += (s, track) => Log.Add(Frame + " entry-end " + track + " " + name);
			entry.Complete += (s, track, count) => Log.Add(Frame + " entry-complete " + track + " " + name + " x" + count);
			entry.Event += (s, track, e) => Log.Add(Frame + " entry-event " + track + " " + name + " " + e.Data.Name);
		}

		public override void SetAnimation(int track, string name, bool loop) => Watch(Animation.state.SetAnimation(track, name, loop));
		public override void AddAnimation(int track, string name, bool loop, float delay) => Watch(Animation.state.AddAnimation(track, name, loop, delay));
		public override void ClearTrack(int track) => Animation.state.ClearTrack(track);
		public override void ClearTracks() => Animation.state.ClearTracks();
		public override void SetStateTimeScale(float scale) => Animation.state.TimeScale = scale;
		public override void SetComponentTimeScale(float scale) => Animation.timeScale = scale;
		public override void SetEntryTimeScale(int track, float scale) => Animation.state.GetCurrent(track).TimeScale = scale;
		public override void SetMix(string from, string to, float duration) => Animation.state.Data.SetMix(from, to, duration);
		public override void Update(float delta) => Animation.Update(delta);
		public override string StateName() => Animation.state.ToString();

		public override string Tracks()
		{
			var builder = new StringBuilder();
			ExposedList<TrackEntry> tracks = Animation.state.Tracks;
			for (int i = 0; i < tracks.Count; i++)
			{
				builder.Append('[').Append(i).Append("] ");
				for (TrackEntry entry = tracks.Items[i]; entry != null; entry = (TrackEntry)Fields.SpineNext.GetValue(entry))
				{
					builder.Append(Entry(entry.ToString(), entry.Time, entry.LastTime, entry.EndTime, entry.Delay, entry.Loop, entry.TimeScale, entry.Mix, (float)Fields.SpineMixTime.GetValue(entry), (float)Fields.SpineMixDuration.GetValue(entry)));
					var previous = (TrackEntry)Fields.SpinePrevious.GetValue(entry);
					if (previous != null)
					{
						builder.Append(" previous=").Append(Entry(previous.ToString(), previous.Time, previous.LastTime, previous.EndTime, previous.Delay, previous.Loop, previous.TimeScale, previous.Mix, 0f, 0f));
					}
					builder.Append(" -> ");
				}
				builder.Append('\n');
			}
			return builder.ToString();
		}
	}

	private sealed class BakedSide : Side
	{
		public readonly SpineCompactPlayback Playback;

		/// <summary>Set when an event listener saw this frame's Transforms (Spine syncs them after Apply).</summary>
		public string PhaseError;

		private readonly Transform[] m_Transforms;

		private readonly Matrix4x4[] m_Snapshot;

		public BakedSide(SpineCompactPlayback playback)
		{
			Playback = playback;
			m_Transforms = playback.GetComponentsInChildren<Transform>(true);
			m_Snapshot = new Matrix4x4[m_Transforms.Length];
			Snapshot();
			SpineCompactAnimationState state = playback.State;
			state.Event += (s, track, e) => CheckPhase(e.Name);
			state.Start += (s, track) => { Log.Add(Frame + " start " + track + " " + s); OnStart?.Invoke(this, track); };
			state.End += (s, track) => { Log.Add(Frame + " end " + track + " " + s); OnEnd?.Invoke(this, track); };
			state.Complete += (s, track, count) => { Log.Add(Frame + " complete " + track + " " + s + " x" + count); OnComplete?.Invoke(this, track, count); };
			state.Event += (s, track, e) => { Log.Add(Frame + " event " + track + " " + e.Name + " " + e.Int + " " + F(e.Float) + " " + (e.String ?? "<null>")); OnEvent?.Invoke(this, track, e.Name); };
		}

		private void Watch(SpineCompactTrackEntry entry)
		{
			string name = entry.ToString();
			entry.Start += (s, track) => Log.Add(Frame + " entry-start " + track + " " + name);
			entry.End += (s, track) => Log.Add(Frame + " entry-end " + track + " " + name);
			entry.Complete += (s, track, count) => Log.Add(Frame + " entry-complete " + track + " " + name + " x" + count);
			entry.Event += (s, track, e) => Log.Add(Frame + " entry-event " + track + " " + name + " " + e.Name);
		}

		public override void SetAnimation(int track, string name, bool loop) => Watch(Playback.State.SetAnimation(track, name, loop));
		public override void AddAnimation(int track, string name, bool loop, float delay) => Watch(Playback.State.AddAnimation(track, name, loop, delay));
		public override void ClearTrack(int track) => Playback.State.ClearTrack(track);
		public override void ClearTracks() => Playback.State.ClearTracks();
		public override void SetStateTimeScale(float scale) => Playback.State.TimeScale = scale;
		public override void SetComponentTimeScale(float scale) => Playback.TimeScale = scale;
		public override void SetEntryTimeScale(int track, float scale) => Playback.State.GetCurrent(track).TimeScale = scale;
		public override void SetMix(string from, string to, float duration) => Playback.State.Data.SetMix(from, to, duration);

		public override void Update(float delta)
		{
			Playback.Update(delta);
			Playback.LateUpdate();
			Snapshot();
		}

		private void Snapshot()
		{
			for (int i = 0; i < m_Transforms.Length; i++)
			{
				m_Snapshot[i] = Matrix4x4.TRS(m_Transforms[i].localPosition, m_Transforms[i].localRotation, m_Transforms[i].localScale);
			}
		}

		private void CheckPhase(string eventName)
		{
			for (int i = 0; PhaseError == null && i < m_Transforms.Length; i++)
			{
				if (m_Snapshot[i] != Matrix4x4.TRS(m_Transforms[i].localPosition, m_Transforms[i].localRotation, m_Transforms[i].localScale))
				{
					PhaseError = "frame " + Frame + ": " + m_Transforms[i].name + " already moved when event " + eventName + " was dispatched";
				}
			}
		}

		public override string StateName() => Playback.State.ToString();

		public override string Tracks()
		{
			var builder = new StringBuilder();
			IReadOnlyList<SpineCompactTrackEntry> tracks = Playback.State.Tracks;
			for (int i = 0; i < tracks.Count; i++)
			{
				builder.Append('[').Append(i).Append("] ");
				for (SpineCompactTrackEntry entry = tracks[i]; entry != null; entry = (SpineCompactTrackEntry)Fields.CompactNext.GetValue(entry))
				{
					builder.Append(Entry(entry.ToString(), entry.Time, entry.LastTime, entry.EndTime, entry.Delay, entry.Loop, entry.TimeScale, entry.Mix, (float)Fields.CompactMixTime.GetValue(entry), (float)Fields.CompactMixDuration.GetValue(entry)));
					var previous = (SpineCompactTrackEntry)Fields.CompactPrevious.GetValue(entry);
					if (previous != null)
					{
						builder.Append(" previous=").Append(Entry(previous.ToString(), previous.Time, previous.LastTime, previous.EndTime, previous.Delay, previous.Loop, previous.TimeScale, previous.Mix, 0f, 0f));
					}
					builder.Append(" -> ");
				}
				builder.Append('\n');
			}
			return builder.ToString();
		}
	}

	private sealed class Scenario
	{
		public string Name;
		public string Initial = string.Empty;
		public bool InitialLoop;
		public int Frames;
		/// <summary>Commands before frame f's update (frame 0 runs right after initialisation, with every listener attached).</summary>
		public Action<Side, int> Before;
		public Func<int, float> Delta = frame => 1f / 60f;
	}

	/// <summary>
	/// CakeRaceHUD.SetTimeBombMode: clear, set Intro on track 0, then layer the
	/// later timer modes on the tracks above it without clearing. This is the
	/// real stacked sequence, not a synthetic multi-track case.
	/// </summary>
	private static string RunStackedTimer()
	{
		SpineBakeParity.Rig rig = SpineBakeParity.Batch7[0];
		SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.DataPath);
		if (dataAsset == null) return rig.Name + ": missing " + rig.DataPath;
		var scenario = new Scenario
		{
			Name = "CakeRaceHUD stacked timer",
			Frames = 180,
			Before = (side, frame) =>
			{
				if (frame == 0)
				{
					side.ClearTracks();
					side.SetAnimation(0, "Intro", false);
				}
				if (frame == 20) side.SetAnimation(1, "Idle_Normal", true);
				if (frame == 60) side.SetAnimation(2, "Idle_Intermediate", true);
				if (frame == 100) side.SetAnimation(3, "Idle_Critical", true);
				if (frame == 140) side.SetAnimation(4, "TimesUp2", true);
			},
		};
		return RunScenario(rig, dataAsset, scenario, out _, out _);
	}

	public static string Run()
	{
		int scenarios = 0;
		int callbacks = 0;
		int events = 0;
		foreach (SpineBakeParity.Rig rig in new[] { SpineBakeParity.ElPorkado, SpineBakeParity.WheelDialog }
			.Concat(SpineBakeParity.Batch1).Concat(SpineBakeParity.Batch2).Concat(SpineBakeParity.Batch3)
			.Concat(SpineBakeParity.Batch4).Concat(SpineBakeParity.Batch5).Concat(SpineBakeParity.Batch6)
			.Concat(SpineBakeParity.Batch7).Concat(SpineBakeParity.Batch7Constraints).Concat(SpineBakeParity.Batch8Ik)
			.Concat(SpineBakeParity.Batch8Crates).Concat(SpineBakeParity.CrateRigs()))
		{
			SkeletonDataAsset dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(rig.DataPath);
			SkeletonData data = dataAsset.GetSkeletonData(false);
			foreach (Scenario scenario in Scenarios(data, rig.SkinName))
			{
				string error = RunScenario(rig, dataAsset, scenario, out int logged, out int fired);
				if (error != null)
				{
					return error;
				}
				scenarios++;
				callbacks += logged;
				events += fired;
			}
		}
		string stacked = RunStackedTimer();
		if (stacked != null)
		{
			return stacked;
		}
		if (events == 0)
		{
			return "Callback parity: no scenario fired an authored event";
		}
		Debug.Log("Spine bake callback parity: " + scenarios + " scenarios, " + callbacks + " callbacks (" + events + " events) in the live order and frame");
		return null;
	}

	private static IEnumerable<Scenario> Scenarios(SkeletonData data, string skin)
	{
		var clips = new List<Spine.Animation>();
		foreach (Spine.Animation animation in data.Animations)
		{
			clips.Add(animation);
		}
		string a = clips[0].Name;
		string b = clips[Math.Min(1, clips.Count - 1)].Name;
		string c = clips[Math.Min(2, clips.Count - 1)].Name;
		int Frames(Spine.Animation animation, float cycles) => Mathf.CeilToInt(animation.Duration * cycles * 60f) + 4;
		if (skin != null && data.FindAnimation("Enter") is Spine.Animation intro && data.FindAnimation("Idle") is Spine.Animation idle)
		{
			yield return new Scenario
			{
				Name = "Enter complete to Idle",
				Frames = Frames(intro, 1f) + Frames(idle, 1f),
				Before = (side, frame) =>
				{
					if (frame != 0) return;
					side.OnComplete = (actor, track, _) =>
					{
						if (track != 0) return;
						actor.OnComplete = null;
						actor.SetAnimation(0, "Idle", true);
					};
					side.SetAnimation(0, "Enter", false);
				},
			};
		}

		foreach (Spine.Animation clip in clips)
		{
			string name = clip.Name;
			yield return new Scenario { Name = name + " once", Frames = Frames(clip, 1f), Before = (s, f) => { if (f == 0) s.SetAnimation(0, name, false); } };
			yield return new Scenario { Name = name + " looping", Frames = Frames(clip, 2.5f), Before = (s, f) => { if (f == 0) s.SetAnimation(0, name, true); } };
			yield return new Scenario { Name = name + " from Awake", Initial = name, InitialLoop = false, Frames = Frames(clip, 1f) };
			yield return new Scenario { Name = name + " looping from Awake", Initial = name, InitialLoop = true, Frames = Frames(clip, 2f) };
			yield return new Scenario { Name = name + " set and Update(0), listeners first", Frames = Frames(clip, 1f), Before = (s, f) => { if (f == 0) { s.SetAnimation(0, name, false); s.Update(0f); } } };
			if (HasEvents(clip))
			{
				string other = clips[(clips.IndexOf(clip) + 1) % clips.Count].Name;
				yield return new Scenario
				{
					Name = name + " event listener switches to " + other,
					Frames = Frames(clip, 1f) + 20,
					Before = (s, f) =>
					{
						if (f != 0)
						{
							return;
						}
						int seen = 0;
						s.OnEvent = (side, track, e) =>
						{
							if (seen++ == 0) side.SetAnimation(0, other, false);
						};
						s.SetAnimation(0, name, false);
					},
				};
				yield return new Scenario
				{
					Name = name + " event listener clears the tracks",
					Frames = Frames(clip, 1f) + 20,
					Before = (s, f) =>
					{
						if (f != 0)
						{
							return;
						}
						int seen = 0;
						s.OnEvent = (side, track, e) =>
						{
							if (seen++ == 0) side.ClearTracks();
						};
						s.SetAnimation(0, name, false);
						s.AddAnimation(0, other, false, 0f);
					},
				};
			}
			yield return new Scenario { Name = name + " big steps", Frames = 12, Before = (s, f) => { if (f == 0) s.SetAnimation(0, name, true); }, Delta = f => f % 3 == 1 ? clip.Duration * 1.37f + 0.01f : 1f / 30f };
		}
		yield return new Scenario
		{
			Name = "queue chain " + a + "," + b + "," + c,
			Frames = Frames(clips[0], 1f) + Frames(clips[Math.Min(1, clips.Count - 1)], 1f) + Frames(clips[Math.Min(2, clips.Count - 1)], 1f),
			Before = (s, f) =>
			{
				if (f == 0)
				{
					s.SetAnimation(0, a, false);
					s.AddAnimation(0, b, false, 0f);
					s.AddAnimation(0, c, false, -0.05f);
				}
			},
		};
		yield return new Scenario
		{
			Name = "add on an empty track and with a delay",
			Frames = Frames(clips[0], 1f) + 40,
			Before = (s, f) =>
			{
				if (f == 0) s.AddAnimation(0, a, false, 0f);
				if (f == 1) s.AddAnimation(1, b, true, 0.3f);
				if (f == 3) s.AddAnimation(0, b, false, 0.25f);
			},
		};
		yield return new Scenario
		{
			Name = "replace during a mix",
			Frames = 60,
			Before = (s, f) =>
			{
				if (f == 0) s.SetAnimation(0, a, true);
				if (f == 10) s.SetAnimation(0, b, false);
				if (f == 13) s.SetAnimation(0, c, false);
				if (f == 14) s.SetAnimation(0, a, true);
			},
		};
		yield return new Scenario
		{
			Name = "end listener clears the tracks",
			Frames = 30,
			Before = (s, f) =>
			{
				if (f == 0)
				{
					int ends = 0;
					s.OnEnd = (side, track) =>
					{
						if (track == 0 && ends++ == 0) side.ClearTracks();
					};
					s.SetAnimation(0, a, true);
				}
				if (f == 5) s.SetAnimation(0, b, false);
				if (f == 10) s.SetAnimation(0, c, false);
				if (f == 12) s.AddAnimation(1, a, false, 0f);
			},
		};
		yield return new Scenario
		{
			Name = "end listener sets an animation",
			Frames = Frames(clips[0], 1f) + 30,
			Before = (s, f) =>
			{
				if (f == 0)
				{
					int ends = 0;
					s.OnEnd = (side, track) =>
					{
						if (track == 0 && ends++ == 0) side.SetAnimation(0, c, false);
					};
					s.SetAnimation(0, a, false);
					s.AddAnimation(0, b, false, 0f);
				}
			},
		};
		yield return new Scenario
		{
			Name = "replay the same clip",
			Frames = 30,
			Before = (s, f) =>
			{
				if (f == 0 || f == 5) s.SetAnimation(0, a, false);
			},
		};
		yield return new Scenario
		{
			Name = "clear tracks and two tracks",
			Frames = 50,
			Before = (s, f) =>
			{
				if (f == 0) s.SetAnimation(0, a, false);
				if (f == 5) s.ClearTrack(0);
				if (f == 8) s.SetAnimation(0, b, true);
				if (f == 9) s.SetAnimation(1, a, true);
				if (f == 20) s.AddAnimation(1, c, false, 0f);
				if (f == 30) s.ClearTracks();
				if (f == 33) s.SetAnimation(2, a, false);
			},
		};
		yield return new Scenario
		{
			Name = "time scales",
			Frames = 80,
			Before = (s, f) =>
			{
				if (f == 0)
				{
					s.SetComponentTimeScale(0.5f);
					s.SetStateTimeScale(1.5f);
					s.SetAnimation(0, a, true);
				}
				if (f == 10) s.SetEntryTimeScale(0, 0f);
				if (f == 25) s.SetEntryTimeScale(0, 2f);
				if (f == 40) s.SetComponentTimeScale(0f);
				if (f == 50) s.SetComponentTimeScale(1f);
			},
		};
		yield return new Scenario
		{
			Name = "explicit zero mix",
			Frames = Frames(clips[0], 1f) + 30,
			Before = (s, f) =>
			{
				if (f == 0)
				{
					s.SetMix(a, b, 0f);
					s.SetAnimation(0, a, false);
					s.AddAnimation(0, b, false, 0f);
				}
			},
		};
		yield return new Scenario
		{
			Name = "callbacks that change the track",
			Frames = Frames(clips[0], 1f) + Frames(clips[Math.Min(1, clips.Count - 1)], 1f) + 20,
			Before = (s, f) =>
			{
				if (f != 0)
				{
					return;
				}
				int completes = 0;
				int ends = 0;
				s.OnComplete = (side, track, count) =>
				{
					if (track == 0 && completes++ == 0) side.SetAnimation(0, b, false);
				};
				s.OnEnd = (side, track) =>
				{
					if (track == 0 && ends++ == 1 && side.StateName() == b) side.AddAnimation(0, a, false, 0f);
				};
				s.OnEvent = (side, track, name) =>
				{
					if (track == 0) side.SetAnimation(0, c, false);
				};
				s.SetAnimation(0, a, false);
			},
		};
	}

	private static bool HasEvents(Spine.Animation animation)
	{
		foreach (Timeline timeline in animation.Timelines)
		{
			if (timeline is EventTimeline)
			{
				return true;
			}
		}
		return false;
	}

	private static string RunScenario(SpineBakeParity.Rig rig, SkeletonDataAsset dataAsset, Scenario scenario, out int logged, out int fired)
	{
		logged = 0;
		fired = 0;
		var owner = new GameObject("SpineBakeCallbackParity");
		try
		{
			using (var baked = new SpineBakeParity.BakedInstance(rig.PrefabPath, dataAsset, scenario.Initial, scenario.InitialLoop, rig.PlayerPath, rig.SkinName))
			{
				var live = new LiveSide(owner, dataAsset, baked.Playback, scenario.Initial, scenario.InitialLoop);
				var compact = new BakedSide(baked.Playback);
				var error = new SpineBakeParity.VertexError();
				string label = rig.Name + " [" + scenario.Name + "]";
				for (int frame = 0; frame <= scenario.Frames; frame++)
				{
					live.Frame = frame;
					compact.Frame = frame;
					scenario.Before?.Invoke(live, frame);
					scenario.Before?.Invoke(compact, frame);
					if (frame > 0)
					{
						float delta = scenario.Delta(frame);
						live.Update(delta);
						compact.Update(delta);
					}
					string at = label + " frame " + frame;
					string mismatch = CompareLogs(at, live.Log, compact.Log);
					if (mismatch != null)
					{
						return mismatch;
					}
					string liveTracks = live.Tracks();
					string bakedTracks = compact.Tracks();
					if (liveTracks != bakedTracks)
					{
						return at + ": tracks differ\nSpine:\n" + liveTracks + "Baked:\n" + bakedTracks;
					}
					if (live.StateName() != compact.StateName())
					{
						return at + ": state is '" + compact.StateName() + "', Spine '" + live.StateName() + "'";
					}
					if (frame == 0)
					{
						baked.Playback.LateUpdate();
					}
					string boneError = SpineBakeParity.CompareBones(at, live.Animation.skeleton, baked.Playback.Skeleton);
					if (boneError != null) return boneError;
					string poseError = SpineBakeParity.ComparePose(at, live.Animation.skeleton, baked.Playback, error, exactVertices: true);
					if (poseError != null)
					{
						return poseError;
					}
					if (compact.PhaseError != null)
					{
						return label + ": " + compact.PhaseError;
					}
				}
				logged = live.Log.Count;
				fired = live.Log.FindAll(line => line.Contains(" event ")).Count;
				return error.Check(label, rig.PixelsPerUnit);
			}
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(owner);
			// The live side shares the asset's AnimationStateData with every
			// SkeletonAnimation of the rig (a SetMix would leak into the next
			// scenario and later tests); rebuild it. No game code calls SetMix,
			// so the baked player's per-instance data behaves the same.
			dataAsset.Reset();
		}
	}

	private static string CompareLogs(string at, List<string> live, List<string> baked)
	{
		int count = Math.Max(live.Count, baked.Count);
		for (int i = 0; i < count; i++)
		{
			string expected = i < live.Count ? live[i] : "<nothing>";
			string actual = i < baked.Count ? baked[i] : "<nothing>";
			if (expected != actual)
			{
				return at + ": callback " + i + " is '" + actual + "', Spine has '" + expected + "'";
			}
		}
		return null;
	}
}
