using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Applies a compact parsed-timeline clip to the native bone hierarchy. The
/// evaluation uses the same interval search, CurveTimeline table lookup and
/// float operation order as Spine 3.4.02. Continuous playback keeps the
/// previous pose before a track's first key, as the runtime does.
/// </summary>
[DisallowMultipleComponent]
public sealed class SpineCompactPlayback : MonoBehaviour
{
	public enum TimeSource
	{
		Scaled,
		RealTime
	}

	[SerializeField]
	private TimeSource m_TimeSource;

	[SerializeField]
	private TextAsset m_Clip;

	[SerializeField]
	private string m_ClipName;

	[SerializeField]
	private bool m_PlayAutomatically;

	[SerializeField]
	private float m_DefaultMix;

	private byte[] m_Data;

	private Dictionary<string, Transform> m_Transforms;

	private readonly Dictionary<string, float> m_BoneAngles = new Dictionary<string, float>(StringComparer.Ordinal);

	private readonly Dictionary<string, FollowerState> m_FollowerStates = new Dictionary<string, FollowerState>(StringComparer.Ordinal);

	private sealed class FollowerState
	{
		public float X;
		public float Y;
		public float Rotation;
		public float ScaleX;
		public float ScaleY;
		public float ScaleZ;
	}

	private SpineBakedRenderer[] m_Renderers;

	private Mesh[] m_Meshes;

	private SpineCompactClipData m_Current;

	private bool m_CurrentLoop;

	private bool m_PreviousLoop;

	private SpineCompactClipData[] m_Clips;

	private float m_Time;

	private float m_LastAppliedTime;

	private SpineCompactClipData m_Previous;

	private float m_PreviousTime;

	private float m_MixTime;

	private float m_MixDuration;

	private SpineCompactClipData m_Pending;

	private bool m_PendingLoop;

	private float m_PendingDelay;

	private float m_PendingMixDuration;

	private float m_LastEventTime;

	private bool m_HasLastEventTime;

	private bool m_Completed;

	private bool m_Ended;

	private bool m_DeferSlotVisibility;

	public event Action<SpineCompactEvent> EventFired;

	public event Action<string> Started;

	public event Action<string> Ended;

	public event Action<string> Completed;

	public event Action<bool> VisibilityChanged;

	public TextAsset Clip => m_Clip;

	public string ClipName => m_ClipName;

	public float ClipTime
	{
		get
		{
			if (m_Current != null && m_CurrentLoop && m_Current.Duration > 0f)
			{
				return m_Time % m_Current.Duration;
			}
			return m_Time;
		}
	}

	public float Duration => m_Current != null ? m_Current.Duration : 0f;

	public TimeSource CurrentTimeSource => m_TimeSource;

	public float DefaultMix => m_DefaultMix;

	public void SetDefaultMix(float duration)
	{
		m_DefaultMix = Mathf.Max(0f, duration);
	}

	public void SetTimeSource(TimeSource source)
	{
		m_TimeSource = source;
	}

	public void SetVisible(bool visible)
	{
		Cache();
		for (int i = 0; i < m_Renderers.Length; i++)
		{
			MeshRenderer mesh = m_Renderers[i].GetComponent<MeshRenderer>();
			if (mesh != null)
			{
				mesh.enabled = visible && m_Renderers[i].SetupEnabled;
			}
		}
		if (visible)
		{
			Sample(m_Time);
		}
	}

	public float DebugMixTime => m_MixTime;

	public float DebugMixDuration => m_MixDuration;

	public void Configure(TextAsset clip, string clipName, bool playAutomatically)
	{
		m_Clip = clip;
		m_Data = null;
		m_ClipName = clipName;
		m_PlayAutomatically = playAutomatically;
		m_Current = null;
		m_Clips = null;
	}

	/// <summary>Test/embedded entry point, so a packed clip does not need an asset.</summary>
	public void Configure(byte[] data, string clipName, bool playAutomatically)
	{
		m_Clip = null;
		m_Data = data;
		m_ClipName = clipName;
		m_PlayAutomatically = playAutomatically;
		m_Current = null;
		m_Clips = null;
	}

	public void PlayClip(string clipName, bool loop, bool resetPose = true, float mixDuration = -1f)
	{
		float mix = mixDuration < 0f ? m_DefaultMix : mixDuration;
		if (m_Current != null && m_Current.Name != clipName && mix > 0f)
		{
			SpineCompactClipData previous = m_Current;
			bool previousLoop = m_CurrentLoop;
			float previousTime = m_Time;
			if (!SetCurrent(clipName)) return;
			m_Previous = previous;
			m_PreviousTime = previousTime;
			m_PreviousLoop = previousLoop;
			m_MixTime = 0f;
			m_MixDuration = mix;
			m_CurrentLoop = loop;
			ResetPose();
			ApplySetupVisibility();
			Sample(0f);
			return;
		}
		Play(clipName, resetPose, loop);
	}

	public void Play(string clipName, bool resetPose = true)
	{
		Play(clipName, resetPose, (bool?)null);
	}

	private void Play(string clipName, bool resetPose, bool? loop)
	{
		bool initial = m_Current == null;
		if (!SetCurrent(clipName))
		{
			return;
		}
		m_CurrentLoop = loop ?? m_Current.Loop;
		if (initial || resetPose)
		{
			ResetPose();
		}
		ApplySetupVisibility();
		Sample(0f);
	}

	/// <summary>
	/// Registers a clip without touching the pose or slot visibility. The first
	/// Update advances it by that frame's deltaTime, matching SkeletonAnimation
	/// after SetAnimation.
	/// </summary>
	public void PlayDeferred(string clipName)
	{
		if (SetCurrent(clipName))
		{
			m_DeferSlotVisibility = true;
			if (m_PlayAutomatically)
			{
				ApplySetupVisibility();
			}
		}
	}

	private void EndCurrent()
	{
		if (m_Current != null && !m_Ended)
		{
			m_Ended = true;
			Ended?.Invoke(m_Current.Name);
		}
	}

	private bool SetCurrent(string clipName)
	{
		byte[] data = m_Clip != null ? m_Clip.bytes : m_Data;
		if (data == null)
		{
			return false;
		}
		if (m_Clips == null)
		{
			m_Clips = SpineCompactFormat.Unpack(data);
		}
		if (m_Clips == null)
		{
			return false;
		}
		foreach (SpineCompactClipData clip in m_Clips)
		{
			if (clip != null && clip.Name == clipName)
			{
				if (m_Current != null && m_Current.Name != clipName)
				{
					EndCurrent();
				}
				m_ClipName = clipName;
				m_Current = clip;
				m_CurrentLoop = clip.Loop;
				m_Previous = null;
				m_Pending = null;
				m_MixTime = 0f;
				m_MixDuration = 0f;
				m_Time = 0f;
				m_LastAppliedTime = 0f;
				m_LastEventTime = -1f;
				m_HasLastEventTime = true;
				m_Completed = false;
				m_Ended = false;
				m_DeferSlotVisibility = false;
				Cache();
				Started?.Invoke(clipName);
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// Advance the real playback clock. Update calls this with Time.deltaTime;
	/// the acceptance probe calls it directly with a fixed step.
	/// </summary>
	public void Tick(float deltaTime)
	{
		if (m_Current == null)
		{
			if (m_PlayAutomatically)
			{
				PlayDeferred(m_ClipName);
			}
			if (m_Current == null)
			{
				return;
			}
		}
		if (m_Completed)
		{
			if (!m_Ended)
			{
				m_Ended = true;
				Ended?.Invoke(m_Current.Name);
			}
			return;
		}
		float lastApplied = m_LastAppliedTime;
		m_Time += deltaTime;
		if (m_Previous != null)
		{
			m_PreviousTime += deltaTime;
			m_MixTime += deltaTime;
			if (!m_PreviousLoop && m_Previous.Duration > 0f && m_PreviousTime > m_Previous.Duration)
			{
				m_PreviousTime = m_Previous.Duration;
			}
		}
		if (m_Pending != null && lastApplied >= m_PendingDelay)
		{
			EndCurrent();
			m_Previous = m_Current;
			m_PreviousTime = m_Time;
			m_PreviousLoop = m_CurrentLoop;
			m_MixDuration = m_PendingMixDuration;
			m_MixTime = 0f;
			m_Current = m_Pending;
			m_CurrentLoop = m_PendingLoop;
			m_Ended = false;
			m_Completed = false;
			m_Pending = null;
			m_Time = lastApplied - m_PendingDelay;
			m_LastEventTime = 0f;
			m_HasLastEventTime = true;
		}
		bool completedNow = m_Pending == null && !m_CurrentLoop && m_Current.Duration > 0f
			&& lastApplied < m_Current.Duration && m_Time >= m_Current.Duration;
		Sample(m_Time);
		if (completedNow)
		{
			m_Completed = true;
			Completed?.Invoke(m_Current.Name);
		}
	}

	/// <summary>
	/// Queue a clip with Spine's AddAnimation contract. A non-positive delay
	/// uses the outgoing duration minus the configured mix; promotion happens
	/// on the next update whose previous applied cursor reached that delay.
	/// </summary>
	public void AddAnimation(string clipName, bool loop, float delay, float mixDuration)
	{
		if (m_Clips == null)
		{
			byte[] data = m_Clip != null ? m_Clip.bytes : m_Data;
			if (data == null)
			{
				return;
			}
			m_Clips = SpineCompactFormat.Unpack(data);
		}
		if (m_Clips == null)
		{
			return;
		}
		SpineCompactClipData next = null;
		foreach (SpineCompactClipData clip in m_Clips)
		{
			if (clip != null && clip.Name == clipName)
			{
				next = clip;
				break;
			}
		}
		if (next == null)
		{
			return;
		}
		if (m_Current == null || m_Completed)
		{
			PlayClip(clipName, loop);
			return;
		}
		if (mixDuration <= 0f)
		{
			mixDuration = m_DefaultMix;
		}
		if (delay <= 0f)
		{
			delay += m_Current.Duration - mixDuration;
		}
		m_Pending = next;
		m_PendingLoop = loop;
		m_PendingDelay = delay;
		m_PendingMixDuration = mixDuration;
	}

	public void Seek(float time)
	{
		m_Time = time;
		Sample(time);
	}

	public void Sample(float time)
	{
		if (m_Current == null)
		{
			Play(m_ClipName);
		}
		if (m_Current == null)
		{
			return;
		}
		Cache();
		BuildMeshes();
		if (m_CurrentLoop && m_Current.Duration > 0f)
		{
			time %= m_Current.Duration;
		}
		else if (!m_CurrentLoop && time > m_Current.Duration)
		{
			time = m_Current.Duration;
		}
		float alpha = 1f;
		if (m_Previous != null)
		{
			alpha = m_MixDuration <= 0f ? 1f : m_MixTime / m_MixDuration;
			if (alpha >= 1f)
			{
				alpha = 1f;
			}
		}
		if (m_Previous != null)
		{
			float previousTime = m_PreviousTime;
			if (m_PreviousLoop && m_Previous.Duration > 0f)
			{
				previousTime %= m_Previous.Duration;
			}
			else if (!m_PreviousLoop && previousTime > m_Previous.Duration)
			{
				previousTime = m_Previous.Duration;
			}
			SampleClip(m_Previous, previousTime, 1f, false);
		}
		SampleClip(m_Current, time, alpha, true);
		CommitFollowers();
		m_DeferSlotVisibility = false;
		m_LastAppliedTime = m_Time;
		if (alpha >= 1f)
		{
			m_Previous = null;
		}
	}

	private void SampleClip(SpineCompactClipData clip, float time, float alpha, bool events)
	{
		for (int i = 0; i < clip.Bones.Length; i++)
		{
			ApplyBone(clip, clip.Bones[i], time, alpha);
		}
		for (int i = 0; i < clip.Ears.Length; i++)
		{
			ApplyEar(clip, clip.Ears[i], time, alpha);
		}
		for (int i = 0; i < clip.Followers.Length; i++)
		{
			ApplyFollower(clip, clip.Followers[i], time, alpha);
		}
		for (int i = 0; i < clip.Slots.Length; i++)
		{
			ApplySlot(clip.Slots[i], time);
		}
		for (int i = 0; i < clip.Colors.Length; i++)
		{
			ApplyColor(clip, clip.Colors[i], time, alpha);
		}
		if (events)
		{
			DispatchEvents(m_HasLastEventTime ? m_LastEventTime : -1f, time);
			m_LastEventTime = time;
			m_HasLastEventTime = true;
		}
	}

	private void ApplyBone(SpineCompactClipData clip, SpineCompactBoneTrack track, float time, float alpha)
	{
		Transform transform = Find(track.Path);
		if (transform == null || track.Times == null || track.Times.Length == 0 || time < track.Times[0])
		{
			return;
		}
		if (track.Kind == 1)
		{
			float target = track.DataRotation + EvaluateAngle(track.Times, track.X, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time);
			float current = m_BoneAngles.TryGetValue(track.Path, out float angle) ? angle : transform.localRotation.eulerAngles.z;
			float delta = target - current;
			while (delta > 180f)
			{
				delta -= 360f;
			}
			while (delta < -180f)
			{
				delta += 360f;
			}
			float next = current + delta * alpha;
			m_BoneAngles[track.Path] = next;
			transform.localRotation = Quaternion.Euler(0f, 0f, next);
		}
		else if (track.Kind == 2)
		{
			float value = Evaluate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time);
			float targetX = track.DataScaleX * value;
			float targetY = track.DataScaleY * Evaluate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time);
			Vector3 scale = transform.localScale;
			scale.x += (targetX - scale.x) * alpha;
			scale.y += (targetY - scale.y) * alpha;
			transform.localScale = scale;
		}
		else
		{
			float targetX = EvaluateTranslate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time, track.DataX);
			float targetY = EvaluateTranslate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time, track.DataY);
			Vector3 position = transform.localPosition;
			position.x += (targetX - position.x) * alpha;
			position.y += (targetY - position.y) * alpha;
			transform.localPosition = position;
		}
	}

	private void ApplyEar(SpineCompactClipData clip, SpineCompactEarTrack track, float time, float alpha)
	{
		Transform ear = Find(track.Path);
		Transform face = Find(track.FacePath);
		if (ear == null || face == null || track.Times == null || track.Times.Length == 0 || time < track.Times[0])
		{
			return;
		}
		if (track.Kind == 0)
		{
			float x = EvaluateTranslate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time, track.DataX);
			float y = EvaluateTranslate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time, track.DataY);
			Vector3 world = face.TransformPoint(new Vector3(x, y, 0f));
			Vector3 targetPosition = ear.parent != null ? ear.parent.InverseTransformPoint(world) : world;
			if (alpha >= 1f)
			{
				ear.localPosition = targetPosition;
			}
			else
			{
				ear.localPosition += (targetPosition - ear.localPosition) * alpha;
			}
		}
		else if (track.Kind == 1)
		{
			float chain = 0f;
			for (int i = 0; i < track.RotationChain.Length; i++)
			{
				Transform ancestor = Find(track.RotationChain[i]);
				if (ancestor != null)
				{
					chain += ancestor.localEulerAngles.z;
				}
			}
			float local = track.DataRotation + EvaluateAngle(track.Times, track.X, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time);
			float target = chain + local;
			float current = ear.localRotation.eulerAngles.z;
			float delta = target - current;
			while (delta > 180f) delta -= 360f;
			while (delta < -180f) delta += 360f;
			ear.localRotation = Quaternion.Euler(0f, 0f, current + delta * alpha);
		}
		else
		{
			float x = track.DataScaleX * Evaluate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time);
			float y = track.DataScaleY * Evaluate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time);
			Vector3 targetScale = new Vector3(x, y, 1f);
			ear.localScale = alpha >= 1f ? targetScale : ear.localScale + (targetScale - ear.localScale) * alpha;
		}
	}

	private void ApplyFollower(SpineCompactClipData clip, SpineCompactFollowerTrack track, float time, float alpha)
	{
		if (track.Times == null || track.Times.Length == 0 || time < track.Times[0])
		{
			return;
		}
		if (!m_FollowerStates.TryGetValue(track.Path, out FollowerState state))
		{
			Transform missing = Find(track.Path);
			if (missing == null)
			{
				return;
			}
			state = new FollowerState
			{
				X = missing.localPosition.x,
				Y = missing.localPosition.y,
				Rotation = missing.localRotation.eulerAngles.z,
				ScaleX = missing.localScale.x,
				ScaleY = missing.localScale.y,
				ScaleZ = missing.localScale.z
			};
			m_FollowerStates[track.Path] = state;
		}
		if (track.HasX || track.HasY)
		{
			// Keep Spine's complete expression here. Materialising a rounded
			// target first loses the one ULP that the real timeline preserves
			// while subtracting the current bone value.
			if (time >= track.Times[track.Times.Length - 1])
			{
				state.X += (track.DataX + track.X[track.X.Length - 1] - state.X) * alpha;
				state.Y += (track.DataY + track.Y[track.Y.Length - 1] - state.Y) * alpha;
			}
			else
			{
				int index = Frame(track.Times, time);
				float percent = Percent(track.Times, index, time);
				float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], clip.CurveCatalog, percent);
				state.X += (track.DataX + track.X[index] + (track.X[index + 1] - track.X[index]) * curve - state.X) * alpha;
				state.Y += (track.DataY + track.Y[index] + (track.Y[index + 1] - track.Y[index]) * curve - state.Y) * alpha;
			}
		}
		if (track.HasScaleX || track.HasScaleY)
		{
			if (time >= track.Times[track.Times.Length - 1])
			{
				state.ScaleX += (track.DataScaleX * track.X[track.X.Length - 1] - state.ScaleX) * alpha;
				state.ScaleY += (track.DataScaleY * track.Y[track.Y.Length - 1] - state.ScaleY) * alpha;
			}
			else
			{
				int index = Frame(track.Times, time);
				float percent = Percent(track.Times, index, time);
				float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], clip.CurveCatalog, percent);
				state.ScaleX += (track.DataScaleX * (track.X[index] + (track.X[index + 1] - track.X[index]) * curve) - state.ScaleX) * alpha;
				state.ScaleY += (track.DataScaleY * (track.Y[index] + (track.Y[index + 1] - track.Y[index]) * curve) - state.ScaleY) * alpha;
			}
		}
		if (track.HasScaleZ)
		{
			state.ScaleZ = track.DataScaleZ;
		}
		if (track.HasRotation)
		{
			float target = track.DataRotation + EvaluateAngle(track.Times, track.X, track.CurveTypes, track.CurveOffsets, clip.CurveCatalog, time);
			float delta = target - state.Rotation;
			while (delta > 180f)
			{
				delta -= 360f;
			}
			while (delta < -180f)
			{
				delta += 360f;
			}
			state.Rotation += delta * alpha;
		}
	}

	private void CommitFollowers()
	{
		foreach (KeyValuePair<string, FollowerState> pair in m_FollowerStates)
		{
			Transform transform = Find(pair.Key);
			if (transform == null)
			{
				continue;
			}
			FollowerState state = pair.Value;
			transform.localPosition = new Vector3(state.X, state.Y, 0f);
			transform.localRotation = Quaternion.Euler(0f, 0f, state.Rotation);
			transform.localScale = new Vector3(state.ScaleX, state.ScaleY, state.ScaleZ);
		}
	}

	private void ApplySetupVisibility()
	{
		for (int i = 0; i < m_Renderers.Length; i++)
		{
			SpineBakedRenderer renderer = m_Renderers[i];
			MeshRenderer mesh = renderer.GetComponent<MeshRenderer>();
			if (mesh != null)
			{
				mesh.enabled = renderer.SetupEnabled;
			}
			renderer.Color = renderer.SetupColor;
		}
	}

	private void ApplySlot(SpineCompactSlotTrack track, float time)
	{
		if (m_DeferSlotVisibility)
		{
			return;
		}
		if (track.Times == null || track.Times.Length == 0 || time < track.Times[0])
		{
			return;
		}
		int index = StateIndex(track.Times, time);
		string active = index >= 0 ? track.AttachmentNames[index] : null;
		for (int i = 0; i < m_Renderers.Length; i++)
		{
			SpineBakedRenderer renderer = m_Renderers[i];
			if (renderer.SlotIndex != track.SlotIndex)
			{
				continue;
			}
			MeshRenderer mesh = renderer.GetComponent<MeshRenderer>();
			if (mesh != null)
			{
				mesh.enabled = string.Equals(renderer.AttachmentName, active, StringComparison.Ordinal);
			}
		}
	}

	private void ApplyColor(SpineCompactClipData clip, SpineCompactColorTrack track, float time, float alpha)
	{
		if (track.Times == null || track.Times.Length == 0 || time < track.Times[0])
		{
			return;
		}
		Color32 color = ColorAt(clip, track, time);
		for (int i = 0; i < m_Renderers.Length; i++)
		{
			SpineBakedRenderer renderer = m_Renderers[i];
			if (renderer.SlotIndex == track.SlotIndex)
			{
				if (alpha >= 1f)
				{
					renderer.Color = color;
				}
				else
				{
					Color current = renderer.Color;
					renderer.Color = new Color(
						current.r + (color.r / 255f - current.r) * alpha,
						current.g + (color.g / 255f - current.g) * alpha,
						current.b + (color.b / 255f - current.b) * alpha,
						current.a + (color.a / 255f - current.a) * alpha);
				}
			}
		}
	}

	private Color32 ColorAt(SpineCompactClipData clip, SpineCompactColorTrack track, float time)
	{
		int index = Frame(track.Times, time);
		Color32 a = track.Colors[index];
		if (index + 1 >= track.Colors.Length)
		{
			return a;
		}
		Color32 b = track.Colors[index + 1];
		float percent = Percent(track.Times, index, time);
		float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], clip.CurveCatalog, percent);
		return new Color32(
			(byte)Mathf.RoundToInt(Mathf.Lerp(a.r, b.r, curve)),
			(byte)Mathf.RoundToInt(Mathf.Lerp(a.g, b.g, curve)),
			(byte)Mathf.RoundToInt(Mathf.Lerp(a.b, b.b, curve)),
			(byte)Mathf.RoundToInt(Mathf.Lerp(a.a, b.a, curve)));
	}

	private void DispatchEvents(float lastTime, float time)
	{
		if (EventFired == null || m_Current.Events == null || m_Current.Events.Length == 0)
		{
			return;
		}
		if (lastTime > time)
		{
			DispatchEvents(lastTime, float.MaxValue);
			lastTime = -1f;
		}
		else if (lastTime >= m_Current.Events[m_Current.Events.Length - 1].Time)
		{
			return;
		}
		if (time < m_Current.Events[0].Time)
		{
			return;
		}
		int index;
		if (lastTime < m_Current.Events[0].Time)
		{
			index = 0;
		}
		else
		{
			index = Frame(m_Current.Events, lastTime) + 1;
			while (index > 0 && index < m_Current.Events.Length && m_Current.Events[index - 1].Time == m_Current.Events[index].Time)
			{
				index--;
			}
		}
		while (index < m_Current.Events.Length && time >= m_Current.Events[index].Time)
		{
			EventFired(m_Current.Events[index]);
			index++;
		}
	}

	private void ResetPose()
	{
		m_FollowerStates.Clear();
		for (int i = 0; i < m_Current.FollowerSetup.Length; i++)
		{
			SpineCompactTransformSetup setup = m_Current.FollowerSetup[i];
			Transform transform = Find(setup.Path);
			if (transform != null)
			{
				transform.localPosition = setup.Position;
				transform.localRotation = setup.Rotation;
				transform.localScale = setup.Scale;
				m_FollowerStates[setup.Path] = new FollowerState
				{
					X = setup.Position.x,
					Y = setup.Position.y,
					Rotation = setup.Rotation.eulerAngles.z,
					ScaleX = setup.Scale.x,
					ScaleY = setup.Scale.y,
					ScaleZ = setup.Scale.z
				};
			}
		}
		m_BoneAngles.Clear();
		for (int i = 0; i < m_Current.Setup.Length; i++)
		{
			SpineCompactBoneSetup setup = m_Current.Setup[i];
			Transform transform = Find(setup.Path);
			if (transform == null)
			{
				continue;
			}
			transform.localPosition = setup.Position;
			transform.localRotation = Quaternion.Euler(0f, 0f, setup.Rotation);
			transform.localScale = setup.Scale;
			m_BoneAngles[setup.Path] = setup.Rotation;
		}
		for (int i = 0; i < m_Renderers.Length; i++)
		{
			SpineBakedRenderer renderer = m_Renderers[i];
			MeshRenderer mesh = renderer.GetComponent<MeshRenderer>();
			if (mesh != null)
			{
				mesh.enabled = renderer.SetupEnabled;
			}
			renderer.Color = renderer.SetupColor;
		}
	}

	/// <summary>
	/// CurveTimeline.GetCurvePercent with the same table layout and float order.
	/// </summary>
	private static float CurvePercent(byte type, int offset, float[] catalog, float percent)
	{
		percent = Mathf.Clamp01(percent);
		if (type == 0)
		{
			return percent;
		}
		if (type == 1)
		{
			return 0f;
		}
		int i = offset * 19;
		float num = catalog[i];
		if (num == 0f)
		{
			return percent;
		}
		if (num == 1f)
		{
			return 0f;
		}
		i++;
		float num2 = 0f;
		int num3 = i;
		int num4 = i + 18;
		while (i < num4)
		{
			num2 = catalog[i];
			if (num2 >= percent)
			{
				float num5;
				float num6;
				if (i == num3)
				{
					num5 = 0f;
					num6 = 0f;
				}
				else
				{
					num5 = catalog[i - 2];
					num6 = catalog[i - 1];
				}
				return num6 + (catalog[i + 1] - num6) * (percent - num5) / (num2 - num5);
			}
			i += 2;
		}
		float num7 = catalog[i - 1];
		return num7 + (1f - num7) * (percent - num2) / (1f - num2);
	}

	private static float Evaluate(float[] times, float[] values, byte[] types, int[] offsets, float[] catalog, float time)
	{
		if (time < times[0])
		{
			return values[0];
		}
		int index = Frame(times, time);
		if (index + 1 >= times.Length)
		{
			return values[times.Length - 1];
		}
		float percent = Percent(times, index, time);
		float curve = CurvePercent(types[index], offsets[index], catalog, percent);
		return values[index] + (values[index + 1] - values[index]) * curve;
	}

	private static float EvaluateTranslate(float[] times, float[] values, byte[] types, int[] offsets, float[] catalog, float time, float data)
	{
		if (time >= times[times.Length - 1])
		{
			return data + values[times.Length - 1];
		}
		int index = Frame(times, time);
		float percent = Percent(times, index, time);
		float curve = CurvePercent(types[index], offsets[index], catalog, percent);
		return (data + values[index]) + (values[index + 1] - values[index]) * curve;
	}

	private static float EvaluateAngle(float[] times, float[] values, byte[] types, int[] offsets, float[] catalog, float time)
	{
		if (time >= times[times.Length - 1])
		{
			return values[times.Length - 1];
		}
		int index = Frame(times, time);
		float percent = Percent(times, index, time);
		float curve = CurvePercent(types[index], offsets[index], catalog, percent);
		float delta = values[index + 1] - values[index];
		while (delta > 180f)
		{
			delta -= 360f;
		}
		while (delta < -180f)
		{
			delta += 360f;
		}
		return values[index] + delta * curve;
	}

	private static float Percent(float[] times, int index, float time)
	{
		return 1f - (time - times[index + 1]) / (times[index] - times[index + 1]);
	}

	/// <summary>The index of the last key at or before time, matching Spine's interval test.</summary>
	private static int Frame(float[] times, float time)
	{
		int low = 0;
		int high = times.Length;
		while (low < high)
		{
			int middle = (low + high) >> 1;
			if (times[middle] <= time)
			{
				low = middle + 1;
			}
			else
			{
				high = middle;
			}
		}
		return low - 1;
	}

	private static int Frame(SpineCompactEvent[] events, float time)
	{
		int low = 0;
		int high = events.Length;
		while (low < high)
		{
			int middle = (low + high) >> 1;
			if (events[middle].Time <= time)
			{
				low = middle + 1;
			}
			else
			{
				high = middle;
			}
		}
		return low - 1;
	}

	private static int StateIndex(float[] times, float time)
	{
		int index = 0;
		for (int i = 1; i < times.Length; i++)
		{
			if (times[i] > time)
			{
				break;
			}
			index = i;
		}
		return index;
	}

	private void Cache()
	{
		if (m_Transforms != null)
		{
			return;
		}
		m_Transforms = new Dictionary<string, Transform>(StringComparer.Ordinal);
		foreach (Transform child in GetComponentsInChildren<Transform>(true))
		{
			string path = AnimationPath(child);
			m_Transforms[path] = child;
		}
		m_Renderers = CollectOwnRenderers();
	}

	private Transform Find(string path)
	{
		if (m_Transforms.TryGetValue(path, out Transform transform))
		{
			return transform;
		}
		transform = this.transform.Find(path);
		if (transform != null)
		{
			m_Transforms[path] = transform;
		}
		return transform;
	}

	private string AnimationPath(Transform transform)
	{
		if (transform == this.transform)
		{
			return string.Empty;
		}
		string path = transform.name;
		for (Transform parent = transform.parent; parent != null && parent != this.transform; parent = parent.parent)
		{
			path = parent.name + "/" + path;
		}
		return path;
	}

	private SpineBakedRenderer[] CollectOwnRenderers()
	{
		var renderers = new List<SpineBakedRenderer>();
		var stack = new Stack<Transform>();
		for (int i = 0; i < transform.childCount; i++)
		{
			stack.Push(transform.GetChild(i));
		}
		while (stack.Count > 0)
		{
			Transform current = stack.Pop();
			SpineCompactPlayback nested = current.GetComponent<SpineCompactPlayback>();
			if (nested != null && nested != this)
			{
				continue;
			}
			SpineBakedRenderer renderer = current.GetComponent<SpineBakedRenderer>();
			if (renderer != null)
			{
				renderers.Add(renderer);
			}
			for (int i = 0; i < current.childCount; i++)
			{
				stack.Push(current.GetChild(i));
			}
		}
		return renderers.ToArray();
	}

	private void BuildMeshes()
	{
		if (m_Meshes != null || m_Current.Geometry == null)
		{
			return;
		}
		m_Meshes = new Mesh[m_Current.Geometry.Length];
		for (int i = 0; i < m_Meshes.Length; i++)
		{
			SpineCompactGeometry geometry = m_Current.Geometry[i];
			var mesh = new Mesh { name = "SpineCompact_" + i };
			mesh.vertices = geometry.Vertices;
			mesh.uv = geometry.UVs;
			mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
			mesh.RecalculateBounds();
			m_Meshes[i] = mesh;
		}
		foreach (SpineBakedRenderer renderer in m_Renderers)
		{
			MeshFilter filter = renderer.GetComponent<MeshFilter>();
			if (filter != null && renderer.MeshIndex >= 0 && renderer.MeshIndex < m_Meshes.Length)
			{
				filter.sharedMesh = m_Meshes[renderer.MeshIndex];
			}
		}
	}

	private void OnDestroy()
	{
		if (m_Meshes == null)
		{
			return;
		}
		foreach (Mesh mesh in m_Meshes)
		{
			if (mesh == null)
			{
				continue;
			}
			if (Application.isPlaying)
			{
				Destroy(mesh);
			}
			else
			{
				DestroyImmediate(mesh);
			}
		}
		m_Meshes = null;
	}

	private void Update()
	{
		Tick(m_TimeSource == TimeSource.RealTime ? GameTime.RealTimeDelta : UnityEngine.Time.deltaTime);
	}
}
