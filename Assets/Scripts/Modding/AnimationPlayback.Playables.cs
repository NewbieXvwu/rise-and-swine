using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace RiseAndSwine.Modding
{
	public sealed partial class AnimationPlayback
	{
		private void Tick(float delta)
		{
			if (m_GraphBlocked || !ShouldAnimate())
			{
				return;
			}
			ProcessQueue();
			// Event handlers may add, stop or remove states. Iterate a snapshot
			// and dispatch after every state has advanced so AddClip from a
			// subscriber cannot mutate the list being walked.
			PlaybackState[] states = SnapshotStates();
			AdvanceFades(delta, states);
			var pending = new List<PendingEvent>();
			foreach (PlaybackState state in states)
			{
				AdvanceState(state, delta, pending);
			}
			DispatchPending(pending);
			EvaluateNow();
			CompletePendingStates(states);
			PruneTransientStates();
		}

		private PlaybackState[] SnapshotStates()
		{
			var states = new List<PlaybackState>(m_States.Count + m_TransientStates.Count);
			states.AddRange(m_States);
			states.AddRange(m_TransientStates);
			return states.ToArray();
		}

		private void AdvanceFades(float delta, PlaybackState[] states)
		{
			foreach (PlaybackState state in states)
			{
				if (!state.Fading)
				{
					continue;
				}
				bool finished = state.AdvanceFade(delta);
				if (!finished)
				{
					continue;
				}
				if (state.FadeStopAtZero && state.FadeTargetWeight <= 0f)
				{
					StopState(state, true);
				}
			}
		}

		private void AdvanceState(PlaybackState state, float delta, List<PendingEvent> pending)
		{
			if (!state.IsActive || state.Speed == 0f || state.StartedFrame == Time.frameCount)
			{
				return;
			}
			float length = state.Length;
			if (length <= 0f)
			{
				state.PendingComplete = true;
				return;
			}
			float from = state.Time;
			float to = from + delta * state.Speed;
			PlaybackWrapMode wrap = EffectiveWrap(state);
			if (wrap == PlaybackWrapMode.Once)
			{
				if (state.Speed > 0f && to >= length - TerminalEpsilon)
				{
					to = length;
					state.PendingComplete = true;
				}
				else if (state.Speed < 0f && to <= TerminalEpsilon)
				{
					to = 0f;
					state.PendingComplete = true;
				}
			}
			// The legacy engine advances the state before it dispatches the
			// event, so a receiver reading AnimationState.time sees the new
			// time even though the pose is still the previous frame's.
			state.SetTimeInternal(to);
			CollectEvents(state, from, to, pending);
		}

		private void CompletePendingStates(PlaybackState[] states)
		{
			foreach (PlaybackState state in states)
			{
				if (!state.PendingComplete)
				{
					continue;
				}
				state.PendingComplete = false;
				if (state.IsActive)
				{
					state.SetWeightImmediate(0f);
					StopState(state, true);
				}
			}
		}

		private void CollectEvents(PlaybackState state, float from, float to, List<PendingEvent> pending)
		{
			if (state.Speed == 0f || from == to)
			{
				return;
			}
			if (!state.EventCursorPrimed)
			{
				state.EventCursor = state.Speed >= 0f ? from - EventEpsilon : from + EventEpsilon;
				state.EventCursorPrimed = true;
			}
			float cursor = state.EventCursor;
			AnimationEvent[] events = state.Clip.events;
			if (events == null || events.Length == 0)
			{
				state.EventCursor = to;
				return;
			}
			float length = state.Length;
			PlaybackWrapMode wrap = EffectiveWrap(state);
			var hits = new List<EventHit>();
			if (wrap == PlaybackWrapMode.Loop)
			{
				CollectLoopHits(events, length, cursor, to, hits);
			}
			else if (wrap == PlaybackWrapMode.PingPong)
			{
				CollectPingPongHits(events, length, cursor, to, hits);
			}
			else
			{
				CollectLinearHits(events, cursor, to, hits);
			}
			hits.Sort(CompareHits);
			float nextCursor = to;
			foreach (EventHit hit in hits)
			{
				pending.Add(new PendingEvent { State = state, Event = hit.Event });
				nextCursor = to >= from ? Mathf.Max(nextCursor, hit.Position) : Mathf.Min(nextCursor, hit.Position);
			}
			// A boundary event can sit just past a float-rounded cursor. Move
			// the cursor to the event so the next tick cannot fire it twice.
			state.EventCursor = nextCursor;
		}

		private void DispatchPending(List<PendingEvent> pending)
		{
			foreach (PendingEvent entry in pending)
			{
				if (!this)
				{
					return;
				}
				FireEvent(entry.State, entry.Event);
			}
		}

		private static void CollectLinearHits(AnimationEvent[] events, float from, float to, List<EventHit> hits)
		{
			bool forward = to > from;
			for (int i = 0; i < events.Length; i++)
			{
				AnimationEvent animationEvent = events[i];
				float time = animationEvent.time;
				bool inside = forward ? time > from && time <= to + EventEpsilon : time < from && time >= to - EventEpsilon;
				if (inside)
				{
					hits.Add(new EventHit { Position = time, EventTime = time, Index = i, Event = animationEvent });
				}
			}
		}

		private static void CollectLoopHits(AnimationEvent[] events, float length, float from, float to, List<EventHit> hits)
		{
			if (length <= 0f)
			{
				return;
			}
			bool forward = to > from;
			// Reverse can cross several loops in one tick (3.8 s to 0.8 s on
			// a 1 s clip). Iterate every loop between the endpoints in both
			// directions; the position test below selects the events.
			int first = forward
				? Mathf.FloorToInt(from / length) - 1
				: Mathf.FloorToInt(to / length) - 1;
			if (forward && first < 0 && from >= -EventEpsilon)
			{
				// from is the primed cursor at -epsilon on the first tick;
				// loop -1 would map the clip's length event onto time 0.
				first = 0;
			}
			int last = forward
				? Mathf.FloorToInt(to / length) + 1
				: Mathf.FloorToInt(from / length) + 1;
			for (int i = 0; i < events.Length; i++)
			{
				AnimationEvent animationEvent = events[i];
				for (int loop = first; loop <= last; loop++)
				{
					float position = loop * length + animationEvent.time;
					float slack = IsLoopBoundary(position, length) ? 0f : EventEpsilon;
					bool inside = forward ? position > from && position <= to + slack : position < from && position >= to - slack;
					if (inside)
					{
						hits.Add(new EventHit { Position = position, EventTime = animationEvent.time, Index = i, Event = animationEvent });
					}
				}
			}
		}

		private static void CollectPingPongHits(AnimationEvent[] events, float length, float from, float to, List<EventHit> hits)
		{
			if (length <= 0f)
			{
				return;
			}
			bool forward = to > from;
			float period = 2f * length;
			float min = Mathf.Min(from, to);
			float max = Mathf.Max(from, to);
			int first = Mathf.FloorToInt((min - period) / period) - 1;
			int last = Mathf.FloorToInt((max + period) / period) + 1;
			for (int i = 0; i < events.Length; i++)
			{
				AnimationEvent animationEvent = events[i];
				for (int loop = first; loop <= last; loop++)
				{
					float basePosition = loop * period;
					AddPingPongHit(basePosition + animationEvent.time, length, animationEvent, i, forward, from, to, hits);
					if (animationEvent.time != 0f)
					{
						AddPingPongHit(basePosition + period - animationEvent.time, length, animationEvent, i, forward, from, to, hits);
					}
				}
			}
		}

		private static void AddPingPongHit(float position, float length, AnimationEvent animationEvent, int index, bool forward, float from, float to, List<EventHit> hits)
		{
			float slack = IsLoopBoundary(position, length) ? 0f : EventEpsilon;
			bool inside = forward ? position > from && position <= to + slack : position < from && position >= to - slack;
			if (!inside)
			{
				return;
			}
			foreach (EventHit hit in hits)
			{
				if (hit.Index == index && Mathf.Approximately(hit.Position, position))
				{
					return;
				}
			}
			hits.Add(new EventHit { Position = position, EventTime = animationEvent.time, Index = index, Event = animationEvent });
		}

		private static bool IsLoopBoundary(float position, float length)
		{
			if (length <= 0f)
			{
				return false;
			}
			float phase = Mathf.Repeat(position, length);
			return phase < EventEpsilon || length - phase < EventEpsilon;
		}

		private static int CompareHits(EventHit a, EventHit b)
		{
			int byPosition = a.Position.CompareTo(b.Position);
			if (byPosition != 0)
			{
				return byPosition;
			}
			// At a loop boundary the event at the clip length comes before the
			// one at time zero, matching the legacy engine's order.
			int byEventTime = b.EventTime.CompareTo(a.EventTime);
			if (byEventTime != 0)
			{
				return byEventTime;
			}
			// The legacy engine fires events stored at the same time in reverse
			// asset order.
			return b.Index.CompareTo(a.Index);
		}

		private void EvaluateNow()
		{
			if (m_GraphBlocked || !HasWeight())
			{
				return;
			}
			if (!EnsureGraph())
			{
				return;
			}
			ApplyWeights();
			ApplyTimes();
			m_Graph.Evaluate(0f);
			ApplyMaterialCurves();
			if (m_AnimatePhysics)
			{
				Physics.SyncTransforms();
			}
		}

		private bool HasWeight()
		{
			foreach (PlaybackState state in AllStates())
			{
				if (state.IsActive && state.Weight > 0f)
				{
					return true;
				}
			}
			return false;
		}

		private void ApplyMaterialCurves()
		{
			if (m_MaterialCurves == null || m_MaterialCurves.Length == 0)
			{
				return;
			}
			PlaybackState materialState = null;
			foreach (PlaybackState state in AllStates())
			{
				if (!state.IsActive || !HasMaterialCurves(state))
				{
					continue;
				}
				if (materialState != null)
				{
					if (!m_MaterialBlendErrorLogged)
					{
						Debug.LogError("AnimationPlayback cannot blend material curves from more than one active clip; the material colors are left unchanged.", this);
						m_MaterialBlendErrorLogged = true;
					}
					return;
				}
				materialState = state;
			}
			m_MaterialBlendErrorLogged = false;
			if (materialState == null)
			{
				return;
			}
			for (int i = 0; i < m_MaterialApplications.Count; i++)
			{
				MaterialApplication application = m_MaterialApplications[i];
				application.Used = false;
				application.Color = application.BaseColor;
			}
			float time = EvaluateTime(materialState);
			for (int i = 0; i < m_MaterialCurves.Length; i++)
			{
				MaterialCurveBinding binding = m_MaterialCurves[i];
				if (binding == null || binding.clip != materialState.Name || binding.curve == null || string.IsNullOrEmpty(binding.property))
				{
					continue;
				}
				int dot = binding.property.LastIndexOf('.');
				if (dot <= 0 || dot == binding.property.Length - 1)
				{
					continue;
				}
				Transform target = string.IsNullOrEmpty(binding.path) ? transform : transform.Find(binding.path);
				Renderer renderer = target ? target.GetComponent<Renderer>() : null;
				if (!renderer)
				{
					continue;
				}
				string property = binding.property.Substring(0, dot);
				string channel = binding.property.Substring(dot + 1);
				MaterialApplicationFor(renderer, property).Add(channel, binding.curve.Evaluate(time));
			}
			for (int i = 0; i < m_MaterialApplications.Count; i++)
			{
				MaterialApplication application = m_MaterialApplications[i];
				if (application.Used && application.Renderer)
				{
					application.Material.SetColor(application.Property, application.Color);
				}
			}
		}

		private bool HasMaterialCurves(PlaybackState state)
		{
			for (int i = 0; i < m_MaterialCurves.Length; i++)
			{
				MaterialCurveBinding binding = m_MaterialCurves[i];
				if (binding != null && binding.clip == state.Name)
				{
					return true;
				}
			}
			return false;
		}

		private MaterialApplication MaterialApplicationFor(Renderer renderer, string property)
		{
			for (int i = 0; i < m_MaterialApplications.Count; i++)
			{
				MaterialApplication existing = m_MaterialApplications[i];
				if (existing.Renderer == renderer && existing.Property == property)
				{
					return existing;
				}
			}
			Material material = renderer.material;
			var application = new MaterialApplication
			{
				Renderer = renderer,
				Material = material,
				Property = property,
				BaseColor = material.HasProperty(property) ? material.GetColor(property) : Color.white,
			};
			application.Color = application.BaseColor;
			m_MaterialApplications.Add(application);
			return application;
		}

		private bool ShouldAnimate()
		{
			if (m_Culling != PlaybackCulling.BasedOnRenderers)
			{
				return true;
			}
			if (m_Renderers == null)
			{
				m_Renderers = GetComponentsInChildren<Renderer>(true);
			}
			if (m_Renderers.Length == 0)
			{
				return true;
			}
			foreach (Renderer renderer in m_Renderers)
			{
				if (renderer && renderer.isVisible)
				{
					return true;
				}
			}
			return false;
		}

		private bool EnsureGraph()
		{
			if (m_GraphBlocked)
			{
				return false;
			}
			if (!m_Animator)
			{
				Animator existing = GetComponent<Animator>();
				if (existing && (existing.runtimeAnimatorController || existing.avatar))
				{
					Debug.LogError("AnimationPlayback cannot share an Animator that has a controller or avatar.", this);
					m_GraphBlocked = true;
					return false;
				}
				if (!existing)
				{
					existing = gameObject.AddComponent<Animator>();
					m_AnimatorCreated = true;
				}
				existing.applyRootMotion = false;
				existing.fireEvents = false;
				existing.cullingMode = AnimatorCullingMode.AlwaysAnimate;
				existing.updateMode = AnimatorUpdateMode.Normal;
				m_Animator = existing;
			}
			if (!m_GraphValid || m_GraphDirty)
			{
				RebuildGraph();
			}
			return m_GraphValid;
		}

		private void RebuildGraph()
		{
			if (m_Graph.IsValid())
			{
				m_Graph.Destroy();
			}
			m_Graph = PlayableGraph.Create("AnimationPlayback");
			m_Output = AnimationPlayableOutput.Create(m_Graph, "AnimationPlayback", m_Animator);
			m_Layers.Clear();

			var groups = new SortedDictionary<int, List<PlaybackState>>();
			foreach (PlaybackState state in AllStates())
			{
				if (!state.Clip)
				{
					continue;
				}
				if (!groups.TryGetValue(state.Layer, out List<PlaybackState> list))
				{
					list = new List<PlaybackState>();
					groups.Add(state.Layer, list);
				}
				list.Add(state);
			}

			int layerCount = Mathf.Max(2, groups.Count);
			m_LayerMixer = AnimationLayerMixerPlayable.Create(m_Graph, layerCount);
			int layerIndex = 0;
			foreach (KeyValuePair<int, List<PlaybackState>> group in groups)
			{
				var layer = new LayerPlayables
				{
					Index = layerIndex,
					States = group.Value,
				};
				int inputCount = Mathf.Max(1, group.Value.Count);
				layer.Mixer = AnimationMixerPlayable.Create(m_Graph, inputCount);
				for (int i = 0; i < group.Value.Count; i++)
				{
					PlaybackState state = group.Value[i];
					state.Playable = AnimationClipPlayable.Create(m_Graph, state.Clip);
					state.Playable.SetApplyFootIK(false);
					state.Playable.SetApplyPlayableIK(false);
					state.Playable.SetSpeed(1f);
					state.HasPlayable = true;
					m_Graph.Connect(state.Playable, 0, layer.Mixer, i);
					layer.Mixer.SetInputWeight(i, 0f);
				}
				m_Graph.Connect(layer.Mixer, 0, m_LayerMixer, layerIndex);
				m_LayerMixer.SetInputWeight(layerIndex, 0f);
				m_Layers.Add(layer);
				layerIndex++;
			}
			for (int i = groups.Count; i < layerCount; i++)
			{
				m_LayerMixer.SetInputWeight(i, 0f);
			}
			m_Output.SetSourcePlayable(m_LayerMixer);
			m_GraphValid = true;
			m_GraphDirty = false;
		}

		private void ApplyWeights()
		{
			foreach (LayerPlayables layer in m_Layers)
			{
				float total = 0f;
				for (int i = 0; i < layer.States.Count; i++)
				{
					PlaybackState state = layer.States[i];
					if (state.IsActive)
					{
						total += state.Weight;
					}
				}
				bool any = total > 0f;
				for (int i = 0; i < layer.States.Count; i++)
				{
					PlaybackState state = layer.States[i];
					// The legacy engine normalizes the weights of the states
					// that contribute, so one state at weight 0.5 still shows
					// its full pose.
					float weight = state.IsActive && total > 0f ? state.Weight / total : 0f;
					layer.Mixer.SetInputWeight(i, weight);
				}
				m_LayerMixer.SetInputWeight(layer.Index, any ? 1f : 0f);
			}
		}

		private void ApplyTimes()
		{
			foreach (LayerPlayables layer in m_Layers)
			{
				foreach (PlaybackState state in layer.States)
				{
					if (state.HasPlayable)
					{
						state.Playable.SetTime(EvaluateTime(state));
					}
				}
			}
		}

		private float EvaluateTime(PlaybackState state)
		{
			float length = state.Length;
			if (length <= 0f)
			{
				return 0f;
			}
			float time = state.Time;
			switch (EffectiveWrap(state))
			{
				case PlaybackWrapMode.Loop:
					return Mathf.Repeat(time, length);
				case PlaybackWrapMode.PingPong:
					float phase = Mathf.Repeat(time, 2f * length);
					return phase <= length ? phase : 2f * length - phase;
				default:
					return Mathf.Clamp(time, 0f, length);
			}
		}

		private PlaybackWrapMode EffectiveWrap(PlaybackState state)
		{
			if (state.WrapMode != PlaybackWrapMode.Default)
			{
				return state.WrapMode;
			}
			if (state.RecordedWrapMode != PlaybackWrapMode.Default)
			{
				return state.RecordedWrapMode;
			}
			if (m_WrapMode != PlaybackWrapMode.Default)
			{
				return m_WrapMode;
			}
			return PlaybackWrapMode.Once;
		}

		private void DestroyBackend()
		{
			if (m_Graph.IsValid())
			{
				m_Graph.Destroy();
			}
			m_GraphValid = false;
			m_Layers.Clear();
			foreach (MaterialApplication application in m_MaterialApplications)
			{
				if (application.Material)
				{
					if (Application.isPlaying)
					{
						Destroy(application.Material);
					}
					else
					{
						DestroyImmediate(application.Material);
					}
				}
			}
			m_MaterialApplications.Clear();
			if (m_AnimatorCreated && m_Animator)
			{
				Destroy(m_Animator);
			}
			m_Animator = null;
		}

		private struct PendingEvent
		{
			public PlaybackState State;

			public AnimationEvent Event;
		}

		private struct EventHit
		{
			public float Position;

			public float EventTime;

			public int Index;

			public AnimationEvent Event;
		}

		private sealed class MaterialApplication
		{
			public Renderer Renderer;

			public Material Material;

			public string Property;

			public Color BaseColor;

			public Color Color;

			public bool Used;

			public void Add(string channel, float value)
			{
				Color color = Color;
				switch (channel)
				{
					case "r":
						color.r = value;
						break;
					case "g":
						color.g = value;
						break;
					case "b":
						color.b = value;
						break;
					case "a":
						color.a = value;
						break;
					default:
						return;
				}
				Used = true;
				Color = color;
			}
		}

		private sealed class LayerPlayables
		{
			public int Index;

			public AnimationMixerPlayable Mixer;

			public List<PlaybackState> States;
		}

		private const float EventEpsilon = 1e-6f;

		private const float TerminalEpsilon = 1e-4f;

		private PlayableGraph m_Graph;

		private AnimationPlayableOutput m_Output;

		private AnimationLayerMixerPlayable m_LayerMixer;

		private readonly List<LayerPlayables> m_Layers = new List<LayerPlayables>();

		private readonly List<MaterialApplication> m_MaterialApplications = new List<MaterialApplication>();

		private bool m_MaterialBlendErrorLogged;

		private Animator m_Animator;

		private Renderer[] m_Renderers;

		private bool m_AnimatorCreated;

		private bool m_GraphValid;

		private bool m_GraphDirty = true;

		private bool m_GraphBlocked;
	}
}
