using System;
using System.Collections.Generic;
using UnityEngine;

// The pose of one baked rig: what Spine 3.4 keeps in a Skeleton. Bones are the
// native Transform hierarchy under the player; slots keep the attachment name,
// the float RGBA colour and the draw order. Apply is Animation.Apply/Mix: it
// evaluates the baked timelines with the runtime's interval search, curve
// table and float order, and writes only what a timeline keys, so anything a
// clip does not touch keeps its last value (SetAnimation never resets it).
// UpdateRenderers is the SkeletonRenderer.LateUpdate part: it turns the slot
// state into renderer state.
//
// Visibility has two owners, as with Spine's single MeshRenderer: the
// renderer's `enabled` belongs to consumers (CakeRaceHUD, TextDialog and
// Hide/Show toggle it as they toggled the skeleton's MeshRenderer), and the
// slot's current attachment is `forceRenderingOff`.
//
// Draw order: every slot renderer keeps the source MeshRenderer's sorting
// layer and order, so other objects compare against the skeleton exactly as
// before. Inside the skeleton the draw order becomes a local depth step of
// DrawOrderDepth per draw position (Spine's own zSpacing mechanism). The
// frontmost slot stays at the skeleton's own depth, where the single source
// mesh was, and earlier slots step away from the camera, so a skeleton of n
// slots spans (n - 1) * DrawOrderDepth behind its root. Anything in front of
// the source mesh stays in front of every slot.
public sealed class SpineCompactSkeleton
{
	/// <summary>Local z distance between consecutive draw positions.</summary>
	public const float DrawOrderDepth = 0.0001f;

	/// <summary>The local depth of a slot at a draw position: 0 for the frontmost of slotCount.</summary>
	public static float DrawDepth(int position, int slotCount)
	{
		return DrawOrderDepth * (slotCount - 1 - position);
	}

	private sealed class FollowerState
	{
		public float X;
		public float Y;
		public float Rotation;
		public float ScaleX;
		public float ScaleY;
		public float ScaleZ;
	}

	private readonly Transform m_Root;

	private readonly SpineCompactClipData m_SetupClip;

	private readonly Dictionary<string, Transform> m_Transforms = new Dictionary<string, Transform>(StringComparer.Ordinal);

	private readonly Dictionary<string, float> m_BoneAngles = new Dictionary<string, float>(StringComparer.Ordinal);

	private readonly Dictionary<string, FollowerState> m_FollowerStates = new Dictionary<string, FollowerState>(StringComparer.Ordinal);

	private readonly SpineBakedRenderer[] m_Renderers;

	private readonly MeshRenderer[] m_MeshRenderers;

	private readonly string[] m_SetupAttachments;

	private readonly Color[] m_SetupColors;

	private readonly string[] m_Attachments;

	private readonly Color[] m_Colors;

	private readonly int[] m_DrawOrder;

	private readonly int[] m_DrawPosition;

	private readonly Dictionary<SpineCompactClipData, float[]> m_EventTimes = new Dictionary<SpineCompactClipData, float[]>();

	private bool m_DrawOrderDirty = true;

	private Mesh[] m_Meshes;

	public SpineCompactSkeleton(Transform root, SpineCompactClipData[] clips)
	{
		if (clips == null || clips.Length == 0)
		{
			throw new ArgumentException("A compact skeleton needs at least one clip.", nameof(clips));
		}
		m_Root = root;
		m_SetupClip = clips[0];
		foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
		{
			m_Transforms[AnimationPath(root, child)] = child;
		}
		m_Renderers = CollectOwnRenderers(root);
		m_MeshRenderers = new MeshRenderer[m_Renderers.Length];
		int slotCount = 0;
		foreach (SpineCompactClipData clip in clips)
		{
			slotCount = Mathf.Max(slotCount, clip.SlotCount);
		}
		for (int i = 0; i < m_Renderers.Length; i++)
		{
			m_MeshRenderers[i] = m_Renderers[i].GetComponent<MeshRenderer>();
			slotCount = Mathf.Max(slotCount, m_Renderers[i].SlotIndex + 1);
		}
		m_SetupAttachments = new string[slotCount];
		m_SetupColors = new Color[slotCount];
		for (int i = 0; i < slotCount; i++)
		{
			m_SetupColors[i] = Color.white;
		}
		foreach (SpineBakedRenderer renderer in m_Renderers)
		{
			m_SetupColors[renderer.SlotIndex] = renderer.SlotColor;
			if (renderer.SetupEnabled)
			{
				m_SetupAttachments[renderer.SlotIndex] = renderer.AttachmentName;
			}
		}
		m_Attachments = new string[slotCount];
		m_Colors = new Color[slotCount];
		m_DrawOrder = new int[slotCount];
		m_DrawPosition = new int[slotCount];
		BuildMeshes(m_SetupClip.Geometry);
		SetToSetupPose();
	}

	public int SlotCount => m_Attachments.Length;

	public IReadOnlyList<SpineBakedRenderer> Renderers => m_Renderers;

	/// <summary>The slot's current attachment name, or null when the slot is empty.</summary>
	public string GetAttachment(int slotIndex) => m_Attachments[slotIndex];

	public Color GetSlotColor(int slotIndex) => m_Colors[slotIndex];

	/// <summary>Slot indices from back to front.</summary>
	public IReadOnlyList<int> DrawOrder => m_DrawOrder;

	public void SetToSetupPose()
	{
		SetBonesToSetupPose();
		SetSlotsToSetupPose();
	}

	public void SetBonesToSetupPose()
	{
		m_BoneAngles.Clear();
		foreach (SpineCompactBoneSetup setup in m_SetupClip.Setup)
		{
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
		m_FollowerStates.Clear();
		foreach (SpineCompactTransformSetup setup in m_SetupClip.FollowerSetup)
		{
			Transform transform = Find(setup.Path);
			if (transform == null)
			{
				continue;
			}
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
				ScaleZ = setup.Scale.z,
			};
		}
	}

	public void SetSlotsToSetupPose()
	{
		for (int i = 0; i < m_Attachments.Length; i++)
		{
			m_Attachments[i] = m_SetupAttachments[i];
			m_Colors[i] = m_SetupColors[i];
			m_DrawOrder[i] = i;
		}
		m_DrawOrderDirty = true;
	}

	/// <summary>
	/// Animation.Apply (alpha 1) and Animation.Mix. Events between lastTime
	/// (exclusive) and time (inclusive) are added to events when it is not null.
	/// </summary>
	public void Apply(SpineCompactClipData clip, float lastTime, float time, bool loop, List<SpineCompactEvent> events, float alpha)
	{
		if (loop && clip.Duration != 0f)
		{
			time %= clip.Duration;
			if (lastTime > 0f)
			{
				lastTime %= clip.Duration;
			}
		}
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
			ApplyAttachment(clip.Slots[i], time);
		}
		for (int i = 0; i < clip.Colors.Length; i++)
		{
			ApplyColor(clip, clip.Colors[i], time, alpha);
		}
		if (clip.DrawOrder != null)
		{
			ApplyDrawOrder(clip.DrawOrder, time);
		}
		if (events != null && clip.Events.Length > 0)
		{
			ApplyEvents(clip, EventTimes(clip), lastTime, time, events);
		}
	}

	/// <summary>Writes the follower bones' pose, which SkeletonUtilityBone copied after Apply.</summary>
	public void UpdateFollowers()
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

	/// <summary>
	/// SkeletonRenderer.LateUpdate: shows the slot's current attachment,
	/// places the renderers in draw order and writes the vertex colour.
	/// Colour meshes are only uploaded in Play mode.
	/// </summary>
	public void UpdateRenderers()
	{
		if (m_DrawOrderDirty)
		{
			for (int i = 0; i < m_DrawOrder.Length; i++)
			{
				m_DrawPosition[m_DrawOrder[i]] = i;
			}
			foreach (SpineBakedRenderer renderer in m_Renderers)
			{
				Transform transform = renderer.transform;
				Vector3 position = transform.localPosition;
				position.z = DrawDepth(m_DrawPosition[renderer.SlotIndex], m_DrawOrder.Length);
				transform.localPosition = position;
			}
			m_DrawOrderDirty = false;
		}
		bool upload = Application.isPlaying;
		for (int i = 0; i < m_Renderers.Length; i++)
		{
			SpineBakedRenderer renderer = m_Renderers[i];
			bool shown = string.Equals(m_Attachments[renderer.SlotIndex], renderer.AttachmentName, StringComparison.Ordinal);
			MeshRenderer mesh = m_MeshRenderers[i];
			if (mesh != null && mesh.forceRenderingOff == shown)
			{
				mesh.forceRenderingOff = !shown;
			}
			if (shown && renderer.AnimateColor)
			{
				renderer.SetVertexColor(VertexColor(m_Colors[renderer.SlotIndex], renderer.AttachmentColor), upload);
			}
		}
	}

	/// <summary>
	/// ArraysMeshGenerator.FillVerts with pmaVertexColors (every source
	/// SkeletonRenderer used it) and a white skeleton colour.
	/// </summary>
	public static Color32 VertexColor(Color slot, Color attachment)
	{
		var color = new Color32(0, 0, 0, 0);
		color.a = (byte)(255f * slot.a * attachment.a);
		color.r = (byte)(slot.r * attachment.r * (float)color.a);
		color.g = (byte)(slot.g * attachment.g * (float)color.a);
		color.b = (byte)(slot.b * attachment.b * (float)color.a);
		return color;
	}

	public void DestroyMeshes()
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
				UnityEngine.Object.Destroy(mesh);
			}
			else
			{
				UnityEngine.Object.DestroyImmediate(mesh);
			}
		}
		m_Meshes = null;
		foreach (SpineBakedRenderer renderer in m_Renderers)
		{
			if (renderer != null)
			{
				renderer.ReleaseColorMesh();
			}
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

	/// <summary>AttachmentTimeline.Apply: alpha does not apply to attachments.</summary>
	private void ApplyAttachment(SpineCompactSlotTrack track, float time)
	{
		float[] times = track.Times;
		if (time < times[0])
		{
			return;
		}
		int index = time >= times[times.Length - 1] ? times.Length - 1 : Frame(times, time);
		m_Attachments[track.SlotIndex] = track.AttachmentNames[index];
	}

	/// <summary>ColorTimeline.Apply on the slot's float colour.</summary>
	private void ApplyColor(SpineCompactClipData clip, SpineCompactColorTrack track, float time, float alpha)
	{
		float[] times = track.Times;
		if (time < times[0])
		{
			return;
		}
		Color color;
		if (time >= times[times.Length - 1])
		{
			color = track.Colors[times.Length - 1];
		}
		else
		{
			int index = Frame(times, time);
			Color previous = track.Colors[index];
			Color next = track.Colors[index + 1];
			float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], clip.CurveCatalog, Percent(times, index, time));
			color = new Color(
				previous.r + (next.r - previous.r) * curve,
				previous.g + (next.g - previous.g) * curve,
				previous.b + (next.b - previous.b) * curve,
				previous.a + (next.a - previous.a) * curve);
		}
		Color slot = m_Colors[track.SlotIndex];
		if (alpha < 1f)
		{
			slot.r += (color.r - slot.r) * alpha;
			slot.g += (color.g - slot.g) * alpha;
			slot.b += (color.b - slot.b) * alpha;
			slot.a += (color.a - slot.a) * alpha;
		}
		else
		{
			slot = color;
		}
		m_Colors[track.SlotIndex] = slot;
	}

	/// <summary>DrawOrderTimeline.Apply: alpha does not apply to the draw order.</summary>
	private void ApplyDrawOrder(SpineCompactDrawOrderTrack track, float time)
	{
		float[] times = track.Times;
		if (time < times[0])
		{
			return;
		}
		int index = time >= times[times.Length - 1] ? times.Length - 1 : Frame(times, time);
		int[] order = track.Orders[index];
		if (order == null)
		{
			for (int i = 0; i < m_DrawOrder.Length; i++)
			{
				m_DrawOrder[i] = i;
			}
		}
		else
		{
			for (int i = 0; i < order.Length; i++)
			{
				m_DrawOrder[i] = order[i];
			}
		}
		m_DrawOrderDirty = true;
	}

	/// <summary>EventTimeline.Apply: (lastTime, time], wrapping once when lastTime > time.</summary>
	private static void ApplyEvents(SpineCompactClipData clip, float[] frames, float lastTime, float time, List<SpineCompactEvent> fired)
	{
		int count = frames.Length;
		if (lastTime > time)
		{
			ApplyEvents(clip, frames, lastTime, 2.14748365E+09f, fired);
			lastTime = -1f;
		}
		else if (lastTime >= frames[count - 1])
		{
			return;
		}
		if (time < frames[0])
		{
			return;
		}
		int index;
		if (lastTime < frames[0])
		{
			index = 0;
		}
		else
		{
			index = Frame(frames, lastTime) + 1;
			float frame = frames[index];
			while (index > 0 && frames[index - 1] == frame)
			{
				index--;
			}
		}
		while (index < count && time >= frames[index])
		{
			fired.Add(clip.Events[index]);
			index++;
		}
	}

	private float[] EventTimes(SpineCompactClipData clip)
	{
		if (!m_EventTimes.TryGetValue(clip, out float[] times))
		{
			times = new float[clip.Events.Length];
			for (int i = 0; i < times.Length; i++)
			{
				times[i] = clip.Events[i].Time;
			}
			m_EventTimes[clip] = times;
		}
		return times;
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

	private Transform Find(string path)
	{
		if (m_Transforms.TryGetValue(path, out Transform transform))
		{
			return transform;
		}
		transform = m_Root.Find(path);
		if (transform != null)
		{
			m_Transforms[path] = transform;
		}
		return transform;
	}

	private static string AnimationPath(Transform root, Transform transform)
	{
		if (transform == root)
		{
			return string.Empty;
		}
		string path = transform.name;
		for (Transform parent = transform.parent; parent != null && parent != root; parent = parent.parent)
		{
			path = parent.name + "/" + path;
		}
		return path;
	}

	/// <summary>The player's own slot renderers; a nested player owns its subtree.</summary>
	public static SpineBakedRenderer[] CollectOwnRenderers(Transform root)
	{
		var renderers = new List<SpineBakedRenderer>();
		var stack = new Stack<Transform>();
		for (int i = root.childCount - 1; i >= 0; i--)
		{
			stack.Push(root.GetChild(i));
		}
		while (stack.Count > 0)
		{
			Transform current = stack.Pop();
			if (current.GetComponent<SpineCompactPlayback>() != null)
			{
				continue;
			}
			SpineBakedRenderer renderer = current.GetComponent<SpineBakedRenderer>();
			if (renderer != null)
			{
				renderers.Add(renderer);
			}
			for (int i = current.childCount - 1; i >= 0; i--)
			{
				stack.Push(current.GetChild(i));
			}
		}
		return renderers.ToArray();
	}

	private void BuildMeshes(SpineCompactGeometry[] geometry)
	{
		if (geometry == null || geometry.Length == 0)
		{
			return;
		}
		m_Meshes = new Mesh[geometry.Length];
		for (int i = 0; i < m_Meshes.Length; i++)
		{
			var mesh = new Mesh { name = "SpineCompact_" + i };
			mesh.vertices = geometry[i].Vertices;
			mesh.uv = geometry[i].UVs;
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
}
