using UnityEngine;
using UnityEngine.Animations;

namespace RiseAndSwine.Modding
{
	/// <summary>
	/// One named clip on an <see cref="AnimationPlayback" />. The cursor is a raw
	/// signed time; wrap modes are applied only when the clip is sampled, which
	/// is what <see cref="UnityEngine.AnimationState.time" /> exposes.
	/// </summary>
	public sealed class PlaybackState
	{
		internal PlaybackState(AnimationPlayback owner, AnimationClip clip, string name, PlaybackWrapMode recordedWrap)
		{
			Owner = owner;
			Clip = clip;
			Name = name;
			RecordedWrapMode = recordedWrap;
		}

		public AnimationClip Clip { get; }

		public string Name { get; }

		public float Length => Clip ? Clip.length : 0f;

		public float Time
		{
			get => m_Time;
			set
			{
				if (float.IsNaN(value))
				{
					return;
				}
				m_Time = value;
				EventCursorPrimed = false;
				Owner.OnStateTimeChanged(this);
			}
		}

		public float NormalizedTime
		{
			get
			{
				float length = Length;
				return length > 0f ? m_Time / length : 0f;
			}
			set
			{
				float length = Length;
				if (length <= 0f || float.IsNaN(value))
				{
					return;
				}
				Time = value * length;
			}
		}

		public float Speed
		{
			get => m_Speed;
			set
			{
				if (float.IsNaN(value))
				{
					return;
				}
				m_Speed = value;
				Owner.OnStateSpeedChanged(this);
			}
		}

		public bool Enabled
		{
			get => m_Enabled;
			set
			{
				if (m_Enabled == value)
				{
					return;
				}
				m_Enabled = value;
				if (value)
				{
					if (m_Weight <= 0f)
					{
						m_Weight = 1f;
					}
					m_Completed = false;
					Owner.OnStateEnabled(this);
				}
				else
				{
					CancelFade();
					m_Weight = 0f;
					Owner.OnStateDisabled(this);
				}
			}
		}

		public float Weight
		{
			get => m_Weight;
			set
			{
				float weight = Mathf.Clamp01(value);
				if (Mathf.Approximately(m_Weight, weight) && !Fading)
				{
					return;
				}
				CancelFade();
				m_Weight = weight;
				Owner.OnStateWeightChanged(this);
			}
		}

		public int Layer
		{
			get => m_Layer;
			set
			{
				if (m_Layer == value)
				{
					return;
				}
				m_Layer = value;
				Owner.OnStateLayerChanged(this);
			}
		}

		public PlaybackWrapMode WrapMode
		{
			get => m_WrapMode;
			set => m_WrapMode = value;
		}

		internal AnimationPlayback Owner { get; }

		internal PlaybackWrapMode RecordedWrapMode { get; }

		internal AnimationClipPlayable Playable { get; set; }

		internal bool HasPlayable { get; set; }

		internal bool IsActive => m_Enabled && !m_Completed && Clip != null;

		internal bool IsComplete => m_Completed;

		internal bool Detached { get; set; }

		internal float EventCursor { get; set; }

		internal bool EventCursorPrimed { get; set; }

		internal bool PendingComplete { get; set; }

		internal int StartedFrame { get; set; } = -1;

		internal bool Fading { get; private set; }

		internal float FadeStartWeight { get; private set; }

		internal float FadeTargetWeight { get; private set; }

		internal float FadeElapsed { get; private set; }

		internal float FadeLength { get; private set; }

		internal bool FadeTarget { get; private set; }

		internal bool FadeStopAtZero { get; private set; }

		private float m_Time;

		private float m_Speed = 1f;

		private float m_Weight;

		private bool m_Enabled;

		private bool m_Completed;

		private int m_Layer;

		private PlaybackWrapMode m_WrapMode;

		internal void Activate()
		{
			m_Enabled = true;
			m_Completed = false;
			// An event subscriber can replay the state from this same tick
			// (Time = 0; Play(name)); the old cycle's completion must not stop
			// the new one when the pending events are flushed.
			PendingComplete = false;
		}

		internal void Deactivate(bool rewind)
		{
			m_Enabled = false;
			m_Completed = false;
			PendingComplete = false;
			StartedFrame = -1;
			CancelFade();
			if (rewind)
			{
				m_Time = 0f;
			}
		}

		internal void SetTimeInternal(float value)
		{
			m_Time = value;
		}

		internal void MarkComplete()
		{
			m_Completed = true;
		}

		internal void ClearComplete()
		{
			m_Completed = false;
		}

		internal void SetWeightImmediate(float weight)
		{
			CancelFade();
			m_Weight = Mathf.Clamp01(weight);
		}

		internal void SetWeightFromFade(float weight)
		{
			m_Weight = Mathf.Clamp01(weight);
		}

		internal void BeginFade(float targetWeight, float fadeLength, bool isTarget, bool stopAtZero)
		{
			if (fadeLength <= 0f)
			{
				CancelFade();
				m_Weight = Mathf.Clamp01(targetWeight);
				return;
			}
			Fading = true;
			FadeStartWeight = m_Weight;
			FadeTargetWeight = Mathf.Clamp01(targetWeight);
			FadeElapsed = 0f;
			FadeLength = fadeLength;
			FadeTarget = isTarget;
			FadeStopAtZero = stopAtZero;
		}

		internal void CancelFade()
		{
			Fading = false;
			FadeElapsed = 0f;
			FadeLength = 0f;
			FadeStopAtZero = false;
		}

		/// <summary>Returns true when the fade has finished.</summary>
		internal bool AdvanceFade(float delta)
		{
			if (!Fading)
			{
				return false;
			}
			FadeElapsed += delta;
			// The target lags the source by one tick, which is what the legacy
			// animation engine's cross-fade reports through AnimationState.weight.
			float elapsed = FadeTarget ? FadeElapsed - delta : FadeElapsed;
			float progress = FadeLength > 0f ? Mathf.Clamp01(elapsed / FadeLength) : 1f;
			m_Weight = Mathf.Lerp(FadeStartWeight, FadeTargetWeight, progress);
			if (progress >= 1f)
			{
				Fading = false;
				m_Weight = FadeTargetWeight;
				return true;
			}
			return false;
		}
	}
}
