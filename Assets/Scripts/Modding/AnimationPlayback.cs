using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace RiseAndSwine.Modding
{
	/// <summary>
	/// Drop-in replacement for the legacy <see cref="Animation" /> component
	/// backed by a private PlayableGraph. Clips are sampled synchronously and
	/// events are dispatched from the adapter's own cursor, so a caller that
	/// sets a state's time and calls <see cref="Sample" /> gets the same pose
	/// without waiting for a player-loop phase.
	/// </summary>
	[DisallowMultipleComponent]
	public sealed partial class AnimationPlayback : MonoBehaviour
	{
		// Unity's Animation.CrossFade and Blend fade over 0.3 seconds by default; the
		// adapter keeps the same default.
		private const float DefaultFadeSeconds = 0.3f;

		public AnimationClip Clip
		{
			get => m_Clip;
			set
			{
				if (m_Clip == value)
				{
					return;
				}
				m_Clip = value;
				m_StatesBuilt = false;
				if (value)
				{
					EnsureEntry(value);
				}
				EnsureStates();
				m_GraphDirty = true;
			}
		}

		public bool PlayAutomatically
		{
			get => m_PlayAutomatically;
			set => m_PlayAutomatically = value;
		}

		public PlaybackWrapMode WrapMode
		{
			get => m_WrapMode;
			set => m_WrapMode = value;
		}

		public PlaybackClock Clock
		{
			get => m_Clock;
			set
			{
				if (m_Clock == value)
				{
					return;
				}
				m_Clock = value;
				if (!isActiveAndEnabled)
				{
					return;
				}
				if (value == PlaybackClock.Normal && HasWork)
				{
					AnimationPlaybackPlayerLoop.Register(this);
				}
				else
				{
					AnimationPlaybackPlayerLoop.Unregister(this);
				}
			}
		}

		public PlaybackCulling Culling
		{
			get => m_Culling;
			set => m_Culling = value;
		}

		public bool AnimatePhysics
		{
			get => m_AnimatePhysics;
			set => m_AnimatePhysics = value;
		}

		public bool IsPlaying
		{
			get
			{
				EnsureStates();
				foreach (PlaybackState state in AllStates())
				{
					if (state.IsActive)
					{
						return true;
					}
				}
				return false;
			}
		}

		public PlaybackState GetState(AnimationClip clip)
		{
			EnsureStates();
			PlaybackState state = StateForClip(clip);
			if (state == null)
			{
				Debug.LogError($"AnimationPlayback has no state for clip '{(clip ? clip.name : "null")}'.", this);
			}
			return state;
		}

		public PlaybackState this[string name]
		{
			get
			{
				EnsureStates();
				return StateForName(name);
			}
		}

		public PlaybackState DefaultState
		{
			get
			{
				EnsureStates();
				return StateForClip(m_Clip);
			}
		}

		public event Action<PlaybackState, PlaybackEvent> EventFired;

		/// <summary>Raised after a Once state reaches its end and is stopped.</summary>
		public event Action<PlaybackState> StateCompleted;

		public AnimationClip GetClip(string name)
		{
			EnsureStates();
			if (string.IsNullOrEmpty(name))
			{
				return m_Clip;
			}
			int index = IndexOfName(name);
			return index >= 0 ? m_Clips[index] : null;
		}

		public void AddClip(AnimationClip clip, string name, PlaybackWrapMode clipWrap = PlaybackWrapMode.Default)
		{
			m_StatesBuilt = false;
			EnsureStates();
			string resolved = string.IsNullOrEmpty(name) ? (clip ? clip.name : string.Empty) : name;
			if (clip && clip.legacy)
			{
				Debug.LogError($"AnimationPlayback.AddClip cannot use legacy clip '{clip.name}'. Convert the clip before adding it.", this);
				return;
			}
			PlaybackWrapMode recorded = RecordedWrap(clip);

			int index = IndexOfName(resolved);
			if (index >= 0)
			{
				// Legacy AddClip keeps the existing AnimationState when the name
				// already exists; replacing the table entry would change the
				// default clip and Play() would no longer resolve it.
				m_Clips[index] = clip;
				m_ClipNames[index] = resolved;
				m_ClipWrapModes[index] = recorded;
			}
			else
			{
				AddEntry(clip, resolved, recorded);
				if (clip)
				{
					var state = new PlaybackState(this, clip, resolved, recorded);
					state.WrapMode = clipWrap;
					m_States.Add(state);
				}
			}
			m_StatesBuilt = true;
			m_GraphDirty = true;
		}

		public bool Play(PlaybackStopMode mode = PlaybackStopMode.SameLayer)
		{
			if (!m_Clip)
			{
				Debug.LogError("AnimationPlayback.Play has no default clip.", this);
				return false;
			}
			EnsureStates();
			if (!HasEntry(m_Clip))
			{
				Debug.LogError($"AnimationPlayback.Play's default clip '{m_Clip.name}' is not in m_Clips.", this);
				return false;
			}
			PlaybackState state = StateForClip(m_Clip);
			if (state == null)
			{
				Debug.LogError($"AnimationPlayback.Play could not resolve the default clip '{m_Clip.name}'.", this);
				return false;
			}
			PlayState(state, mode);
			return true;
		}

		public bool Play(string name, PlaybackStopMode mode = PlaybackStopMode.SameLayer)
		{
			EnsureStates();
			PlaybackState state = StateForName(name);
			if (state == null)
			{
				Debug.LogError($"AnimationPlayback has no clip named '{name}'.", this);
				return false;
			}
			PlayState(state, mode);
			return true;
		}

		public bool IsPlayingClip(string name)
		{
			EnsureStates();
			PlaybackState state = StateForName(name);
			return state != null && state.IsActive;
		}

		public void CrossFade(string name, float fadeLength = DefaultFadeSeconds, PlaybackStopMode mode = PlaybackStopMode.SameLayer)
		{
			EnsureStates();
			PlaybackState state = StateForName(name);
			if (state == null)
			{
				Debug.LogError($"AnimationPlayback has no clip named '{name}'.", this);
				return;
			}
			CrossFadeState(state, fadeLength, mode);
		}

		public void Blend(string name, float targetWeight = 1f, float fadeLength = DefaultFadeSeconds)
		{
			EnsureStates();
			PlaybackState state = StateForName(name);
			if (state == null)
			{
				Debug.LogError($"AnimationPlayback has no clip named '{name}'.", this);
				return;
			}
			BlendState(state, targetWeight, fadeLength);
		}

		public PlaybackState PlayQueued(string name, PlaybackQueueMode queue = PlaybackQueueMode.CompleteOthers, PlaybackStopMode mode = PlaybackStopMode.SameLayer)
		{
			return QueueState(name, queue, mode, 0f, false);
		}

		public PlaybackState CrossFadeQueued(string name, float fadeLength = DefaultFadeSeconds, PlaybackQueueMode queue = PlaybackQueueMode.CompleteOthers, PlaybackStopMode mode = PlaybackStopMode.SameLayer)
		{
			return QueueState(name, queue, mode, fadeLength, true);
		}

		public void Stop()
		{
			StopAll(true, true);
		}

		public void Stop(string name)
		{
			EnsureStates();
			PlaybackState state = StateForName(name);
			if (state != null)
			{
				StopState(state, true);
			}
		}

		public void Rewind()
		{
			EnsureStates();
			foreach (PlaybackState state in AllStates())
			{
				RewindState(state);
			}
		}

		public void Rewind(string name)
		{
			EnsureStates();
			PlaybackState state = StateForName(name);
			if (state != null)
			{
				RewindState(state);
			}
		}

		/// <summary>
		/// Samples the current state synchronously. This does not advance time
		/// and does not fire events; the pose stays after a following Stop,
		/// which is what the UI buttons rely on.
		/// </summary>
		/// <summary>
		/// Re-read the installed state after an external player-loop restore.
		/// </summary>
		public static void RefreshPlayerLoopInstallation()
		{
			AnimationPlaybackPlayerLoop.RefreshInstallation();
		}

		public void Sample()
		{
			EnsureStates();
			foreach (PlaybackState state in AllStates())
			{
				if (state.IsActive)
				{
					state.EventCursor = state.Speed >= 0f ? state.Time - EventEpsilon : state.Time + EventEpsilon;
					state.EventCursorPrimed = true;
				}
			}
			if (!m_Awoken && gameObject.activeInHierarchy && NeedsAnimatorToSample())
			{
				// A sibling's OnEnable can sample before our Awake on an active
				// object (the main menu's Start button), and that object still
				// gets Awake and OnDestroy, so it may own a graph. Only this
				// case builds it early: legacy clips keep the direct sampler.
				EvaluateNow(true);
				return;
			}
			if (!m_Awoken || !m_IsEnabled)
			{
				EvaluateDetached();
				return;
			}
			EvaluateNow();
		}

		private void Awake()
		{
			m_Awoken = true;
			EnsureStates();
		}

		private void OnEnable()
		{
			m_IsEnabled = true;
			if (m_PlayAutomatically && m_Clip)
			{
				Play();
			}
			RefreshRegistration();
		}

		private void OnDisable()
		{
			m_IsEnabled = false;
			AnimationPlaybackPlayerLoop.Unregister(this);
			StopAll(true, true);
		}

		private void OnDestroy()
		{
			AnimationPlaybackPlayerLoop.Unregister(this);
			DestroyBackend();
		}

		internal void TickFromPlayerLoop(float delta)
		{
			Tick(delta);
		}

		internal bool HasWork
		{
			get
			{
				if (m_Queue.Count > 0)
				{
					return true;
				}
				for (int i = 0; i < m_States.Count; i++)
				{
					if (m_States[i].IsActive)
					{
						return true;
					}
				}
				for (int i = 0; i < m_TransientStates.Count; i++)
				{
					if (m_TransientStates[i].IsActive)
					{
						return true;
					}
				}
				return false;
			}
		}

		private void Update()
		{
			// Cheap installation guard only; playback evaluation stays in the
			// legacy animation phase. A replay harness can restore a player-loop
			// snapshot after this component registered and remove our node.
			if (m_Clock == PlaybackClock.Normal && HasWork)
			{
				AnimationPlaybackPlayerLoop.EnsureInstalled(this);
			}
		}

		private void FixedUpdate()
		{
			if (!m_IsEnabled || m_Clock != PlaybackClock.Fixed)
			{
				return;
			}
			Tick(Time.fixedDeltaTime);
		}

		internal void OnStateTimeChanged(PlaybackState state)
		{
			RefreshRegistration();
		}

		internal void OnStateSpeedChanged(PlaybackState state)
		{
			RefreshRegistration();
		}

		internal void OnStateEnabled(PlaybackState state)
		{
			RefreshRegistration();
		}

		internal void OnStateDisabled(PlaybackState state)
		{
			RefreshRegistration();
		}

		internal void OnStateWeightChanged(PlaybackState state)
		{
			RefreshRegistration();
		}

		private void RefreshRegistration()
		{
			if (!m_IsEnabled || m_Clock != PlaybackClock.Normal)
			{
				AnimationPlaybackPlayerLoop.Unregister(this);
				return;
			}
			if (HasWork)
			{
				AnimationPlaybackPlayerLoop.Register(this);
			}
			else
			{
				AnimationPlaybackPlayerLoop.Unregister(this);
			}
		}

		internal void OnStateLayerChanged(PlaybackState state)
		{
			m_GraphDirty = true;
		}

		private void PlayState(PlaybackState state, PlaybackStopMode mode)
		{
			if (m_IsEnabled && m_Clock == PlaybackClock.Normal)
			{
				AnimationPlaybackPlayerLoop.Register(this);
			}
			StopScope(mode, state);
			bool added = AttachTransient(state);
			bool wasActive = state.IsActive;
			state.Activate();
			if (!wasActive)
			{
				state.StartedFrame = Time.frameCount;
			}
			state.SetWeightImmediate(1f);
			state.EventCursorPrimed = false;
			PrimeEventCursor(state);
			if (added)
			{
				m_GraphDirty = true;
			}
			// Legacy does not sample inside Play; the first pose appears in the
			// normal animation phase.
		}

		private void CrossFadeState(PlaybackState state, float fadeLength, PlaybackStopMode mode)
		{
			if (m_IsEnabled && m_Clock == PlaybackClock.Normal)
			{
				AnimationPlaybackPlayerLoop.Register(this);
			}
			bool added = AttachTransient(state);
			if (!state.IsActive)
			{
				state.Activate();
				state.StartedFrame = Time.frameCount;
				if (state.Weight <= 0f)
				{
					state.SetWeightImmediate(0f);
				}
				state.EventCursorPrimed = false;
				PrimeEventCursor(state);
			}
			fadeLength = Mathf.Max(0f, fadeLength);
			if (fadeLength <= 0f)
			{
				StopScope(mode, state);
				state.SetWeightImmediate(1f);
			}
			else
			{
				StopScopeForFade(mode, state, fadeLength);
				state.BeginFade(1f, fadeLength, true, false);
			}
			if (added)
			{
				m_GraphDirty = true;
			}
		}

		private void BlendState(PlaybackState state, float targetWeight, float fadeLength)
		{
			if (m_IsEnabled && m_Clock == PlaybackClock.Normal)
			{
				AnimationPlaybackPlayerLoop.Register(this);
			}
			bool added = AttachTransient(state);
			if (!state.IsActive)
			{
				state.Activate();
				state.StartedFrame = Time.frameCount;
				if (state.Weight <= 0f)
				{
					state.SetWeightImmediate(0f);
				}
				state.EventCursorPrimed = false;
				PrimeEventCursor(state);
			}
			state.BeginFade(Mathf.Clamp01(targetWeight), Mathf.Max(0f, fadeLength), true, false);
			if (added)
			{
				m_GraphDirty = true;
			}
		}

		private PlaybackState QueueState(string name, PlaybackQueueMode queue, PlaybackStopMode mode, float fadeLength, bool crossFade)
		{
			if (m_IsEnabled && m_Clock == PlaybackClock.Normal)
			{
				AnimationPlaybackPlayerLoop.Register(this);
			}
			AnimationClip clip = GetClip(name);
			if (!clip)
			{
				Debug.LogError($"AnimationPlayback has no clip named '{name}'.", this);
				return null;
			}
			var state = new PlaybackState(this, clip, name, RecordedWrap(clip))
			{
				Detached = true,
			};
			var entry = new QueuedPlay
			{
				State = state,
				QueueMode = queue,
				StopMode = mode,
				FadeLength = fadeLength,
				CrossFade = crossFade,
			};
			if (queue == PlaybackQueueMode.PlayNow)
			{
				StartQueued(entry);
			}
			else
			{
				m_Queue.Add(entry);
			}
			return state;
		}

		private void StartQueued(QueuedPlay entry)
		{
			PlaybackState state = entry.State;
			state.Detached = false;
			m_TransientStates.Add(state);
			m_GraphDirty = true;
			if (entry.CrossFade)
			{
				CrossFadeState(state, entry.FadeLength, entry.StopMode);
			}
			else
			{
				PlayState(state, entry.StopMode);
			}
		}

		private void ProcessQueue()
		{
			if (m_Queue.Count == 0)
			{
				return;
			}
			for (int i = 0; i < m_Queue.Count; i++)
			{
				QueuedPlay entry = m_Queue[i];
				if (!CanStartQueued(entry))
				{
					continue;
				}
				m_Queue.RemoveAt(i);
				StartQueued(entry);
				i--;
			}
		}

		private bool CanStartQueued(QueuedPlay entry)
		{
			if (entry.QueueMode == PlaybackQueueMode.PlayNow)
			{
				return true;
			}
			int layer = entry.State.Layer;
			foreach (PlaybackState state in AllStates())
			{
				if (state == entry.State || !state.IsActive)
				{
					continue;
				}
				if (entry.StopMode == PlaybackStopMode.All || state.Layer == layer)
				{
					return false;
				}
			}
			return true;
		}

		private void StopScope(PlaybackStopMode mode, PlaybackState except)
		{
			int layer = except != null ? except.Layer : 0;
			foreach (PlaybackState state in AllStates())
			{
				if (state == except || !state.IsActive)
				{
					continue;
				}
				if (mode == PlaybackStopMode.All || state.Layer == layer)
				{
					StopState(state, true);
				}
			}
			for (int i = m_Queue.Count - 1; i >= 0; i--)
			{
				QueuedPlay entry = m_Queue[i];
				if (entry.State == except)
				{
					continue;
				}
				if (mode == PlaybackStopMode.All || entry.State.Layer == layer)
				{
					entry.State.Detached = true;
					m_Queue.RemoveAt(i);
				}
			}
		}

		private void StopScopeForFade(PlaybackStopMode mode, PlaybackState except, float fadeLength)
		{
			int layer = except != null ? except.Layer : 0;
			foreach (PlaybackState state in AllStates())
			{
				if (state == except || !state.IsActive)
				{
					continue;
				}
				if (mode == PlaybackStopMode.All || state.Layer == layer)
				{
					state.BeginFade(0f, fadeLength, false, true);
				}
			}
		}

		private void StopAll(bool rewind, bool clearQueue)
		{
			foreach (PlaybackState state in AllStates())
			{
				if (state.IsActive)
				{
					StopState(state, rewind);
				}
			}
			if (clearQueue)
			{
				foreach (QueuedPlay entry in m_Queue)
				{
					entry.State.Detached = true;
				}
				m_Queue.Clear();
			}
			PruneTransientStates();
		}

		private void StopState(PlaybackState state, bool rewind)
		{
			if (state == null)
			{
				return;
			}
			state.Deactivate(rewind);
			state.EventCursorPrimed = false;
			state.PendingComplete = false;
			if (m_TransientStates.Contains(state))
			{
				state.Detached = true;
			}
		}

		private void RewindState(PlaybackState state)
		{
			state.Time = 0f;
			state.EventCursorPrimed = false;
			state.PendingComplete = false;
		}

		private bool AttachTransient(PlaybackState state)
		{
			if (!state.Detached)
			{
				return false;
			}
			state.Detached = false;
			m_TransientStates.Add(state);
			return true;
		}

		private void PruneTransientStates()
		{
			for (int i = m_TransientStates.Count - 1; i >= 0; i--)
			{
				PlaybackState state = m_TransientStates[i];
				if (state.Detached && !state.IsActive)
				{
					m_TransientStates.RemoveAt(i);
				}
			}
		}

		private void PrimeEventCursor(PlaybackState state)
		{
			float length = state.Length;
			float time = state.Time;
			if (state.Speed >= 0f)
			{
				state.EventCursor = time <= 0f ? -EventEpsilon : time;
			}
			else
			{
				state.EventCursor = time >= length ? length + EventEpsilon : time;
			}
			state.EventCursorPrimed = true;
		}

		private void EnsureStates()
		{
			if (m_StatesBuilt)
			{
				return;
			}
			if (m_Clips == null)
			{
				m_Clips = Array.Empty<AnimationClip>();
			}
			if (m_ClipNames == null)
			{
				m_ClipNames = Array.Empty<string>();
			}
			if (m_ClipWrapModes == null)
			{
				m_ClipWrapModes = Array.Empty<PlaybackWrapMode>();
			}
			if (m_Clip && !HasEntry(m_Clip))
			{
				AddEntry(m_Clip, m_Clip.name, RecordedWrap(m_Clip));
			}
			for (int i = 0; i < m_Clips.Length; i++)
			{
				AnimationClip clip = m_Clips[i];
				if (!clip)
				{
					continue;
				}
				string name = NameAt(i);
				if (StateForName(name) != null)
				{
					continue;
				}
				m_States.Add(new PlaybackState(this, clip, name, WrapAt(i)));
			}
			m_StatesBuilt = true;
		}

		private void EnsureEntry(AnimationClip clip)
		{
			if (!clip || HasEntry(clip))
			{
				return;
			}
			m_StatesBuilt = false;
			AddEntry(clip, clip.name, RecordedWrap(clip));
		}

		private void AddEntry(AnimationClip clip, string name, PlaybackWrapMode recordedWrap)
		{
			int count = m_Clips?.Length ?? 0;
			Array.Resize(ref m_Clips, count + 1);
			Array.Resize(ref m_ClipNames, count + 1);
			Array.Resize(ref m_ClipWrapModes, count + 1);
			m_Clips[count] = clip;
			m_ClipNames[count] = name ?? string.Empty;
			m_ClipWrapModes[count] = recordedWrap;
		}

		private bool HasEntry(AnimationClip clip)
		{
			if (m_Clips == null)
			{
				return false;
			}
			for (int i = 0; i < m_Clips.Length; i++)
			{
				if (m_Clips[i] == clip)
				{
					return true;
				}
			}
			return false;
		}

		private int IndexOfName(string name)
		{
			if (m_Clips == null)
			{
				return -1;
			}
			for (int i = 0; i < m_Clips.Length; i++)
			{
				if (NameAt(i) == name)
				{
					return i;
				}
			}
			return -1;
		}

		private string NameAt(int index)
		{
			if (m_ClipNames != null && index < m_ClipNames.Length && !string.IsNullOrEmpty(m_ClipNames[index]))
			{
				return m_ClipNames[index];
			}
			AnimationClip clip = m_Clips != null && index < m_Clips.Length ? m_Clips[index] : null;
			return clip ? clip.name : string.Empty;
		}

		private PlaybackWrapMode WrapAt(int index)
		{
			if (m_ClipWrapModes != null && index < m_ClipWrapModes.Length)
			{
				return m_ClipWrapModes[index];
			}
			AnimationClip clip = m_Clips != null && index < m_Clips.Length ? m_Clips[index] : null;
			return RecordedWrap(clip);
		}

		private static PlaybackWrapMode RecordedWrap(AnimationClip clip)
		{
			return clip ? (PlaybackWrapMode)clip.wrapMode : PlaybackWrapMode.Default;
		}

		private PlaybackState StateForName(string name)
		{
			if (string.IsNullOrEmpty(name))
			{
				return null;
			}
			foreach (PlaybackState state in AllStates())
			{
				if (state.Name == name)
				{
					return state;
				}
			}
			return null;
		}

		private PlaybackState StateForClip(AnimationClip clip)
		{
			if (!clip)
			{
				return null;
			}
			foreach (PlaybackState state in AllStates())
			{
				if (state.Clip == clip)
				{
					return state;
				}
			}
			return null;
		}

		private IEnumerable<PlaybackState> AllStates()
		{
			foreach (PlaybackState state in m_States)
			{
				yield return state;
			}
			foreach (PlaybackState state in m_TransientStates)
			{
				yield return state;
			}
		}

		private void InvokeReceiver(AnimationEvent animationEvent, PlaybackEvent playbackEvent)
		{
			string name = animationEvent.functionName;
			if (string.IsNullOrEmpty(name))
			{
				return;
			}
			bool found = false;
			MonoBehaviour[] behaviours = GetComponents<MonoBehaviour>();
			foreach (MonoBehaviour behaviour in behaviours)
			{
				if (!behaviour || behaviour == this)
				{
					continue;
				}
				Type type = behaviour.GetType();
				try
				{
					MethodInfo method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
					if (method != null)
					{
						method.Invoke(behaviour, null);
						found = true;
						continue;
					}
					method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(AnimationEvent) }, null);
					if (method != null)
					{
						method.Invoke(behaviour, new object[] { animationEvent });
						found = true;
						continue;
					}
					method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(PlaybackEvent) }, null);
					if (method != null)
					{
						method.Invoke(behaviour, new object[] { playbackEvent });
						found = true;
					}
				}
				catch (AmbiguousMatchException)
				{
					Debug.LogError($"Animation event '{name}' is ambiguous on {type.Name}.", this);
					found = true;
				}
			}
			if (!found)
			{
				bool namedMethod = false;
				foreach (MonoBehaviour behaviour in behaviours)
				{
					if (!behaviour || behaviour == this)
					{
						continue;
					}
					foreach (MethodInfo candidate in behaviour.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
					{
						if (candidate.Name != name)
						{
							continue;
						}
						namedMethod = true;
						Debug.LogError($"Animation event '{name}' on {behaviour.GetType().Name} has parameters this adapter cannot pass; only parameterless, AnimationEvent and PlaybackEvent receivers are supported.", behaviour);
					}
				}
				if (!namedMethod && animationEvent.messageOptions == SendMessageOptions.RequireReceiver)
				{
					Debug.LogError($"Animation event '{name}' has no receiver on '{base.name}'.", this);
				}
			}
		}

		private void FireEvent(PlaybackState state, AnimationEvent animationEvent)
		{
			var playbackEvent = new PlaybackEvent(animationEvent);
			InvokeReceiver(animationEvent, playbackEvent);
			EventFired?.Invoke(state, playbackEvent);
		}

		[SerializeField]
		private AnimationClip m_Clip;

		[SerializeField]
		private AnimationClip[] m_Clips = Array.Empty<AnimationClip>();

		[SerializeField]
		private string[] m_ClipNames = Array.Empty<string>();

		[SerializeField]
		private PlaybackWrapMode[] m_ClipWrapModes = Array.Empty<PlaybackWrapMode>();

		[SerializeField]
		private bool m_PlayAutomatically = true;

		[SerializeField]
		private PlaybackWrapMode m_WrapMode;

		[SerializeField]
		private PlaybackClock m_Clock;

		[SerializeField]
		private PlaybackCulling m_Culling;

		[SerializeField]
		private bool m_AnimatePhysics;

		// Legacy clips can animate material properties through curve bindings
		// that a Playables graph does not evaluate. The A2 conversion copied
		// those curves here so the adapter can apply them with the same clock
		// and weights as the transform curves.
		[SerializeField]
		private MaterialCurveBinding[] m_MaterialCurves = Array.Empty<MaterialCurveBinding>();

		// A legacy clip can animate the Animation component's own m_Enabled.
		// The A2 conversion kept those curves typed here; the adapter applies
		// them to itself after sampling.
		[SerializeField]
		private PlaybackCurveBinding[] m_PlaybackCurves = Array.Empty<PlaybackCurveBinding>();

		[Serializable]
		private sealed class PlaybackCurveBinding
		{
			public string clip;

			public string path;

			public string property;

			public AnimationCurve curve;
		}

		[Serializable]
		private sealed class MaterialCurveBinding
		{
			public string clip;

			public string path;

			public string property;

			public AnimationCurve curve;

			[NonSerialized]
			public Renderer Target;

			[NonSerialized]
			public string BaseProperty;

			[NonSerialized]
			public string Channel;

			[NonSerialized]
			public bool Resolved;
		}

		private readonly List<PlaybackState> m_States = new List<PlaybackState>();

		private readonly List<PlaybackState> m_TransientStates = new List<PlaybackState>();

		private readonly List<QueuedPlay> m_Queue = new List<QueuedPlay>();

		private bool m_IsEnabled = true;

		private sealed class QueuedPlay
		{
			public PlaybackState State;

			public PlaybackQueueMode QueueMode;

			public PlaybackStopMode StopMode;

			public float FadeLength;

			public bool CrossFade;
		}
	}
}
