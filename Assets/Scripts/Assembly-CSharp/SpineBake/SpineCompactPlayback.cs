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
	[SerializeField]
	private TextAsset m_Clip;

	[SerializeField]
	private string m_ClipName;

	[SerializeField]
	private bool m_PlayAutomatically;

	private byte[] m_Data;

	private Dictionary<string, Transform> m_Transforms;

	private readonly Dictionary<string, float> m_BoneAngles = new Dictionary<string, float>(StringComparer.Ordinal);

	private readonly Dictionary<string, float> m_FollowerAngles = new Dictionary<string, float>(StringComparer.Ordinal);

	private SpineBakedRenderer[] m_Renderers;

	private Mesh[] m_Meshes;

	private SpineCompactClipData m_Current;

	private SpineCompactClipData[] m_Clips;

	private float m_Time;

	private float m_LastEventTime;

	private bool m_HasLastEventTime;

	public event Action<SpineCompactEvent> EventFired;

	public TextAsset Clip => m_Clip;

	public string ClipName => m_ClipName;

	public float ClipTime
	{
		get
		{
			if (m_Current != null && m_Current.Loop && m_Current.Duration > 0f)
			{
				return m_Time % m_Current.Duration;
			}
			return m_Time;
		}
	}

	public float Duration => m_Current != null ? m_Current.Duration : 0f;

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

	public void Play(string clipName, bool resetPose = true)
	{
		bool initial = m_Current == null;
		byte[] data = m_Clip != null ? m_Clip.bytes : m_Data;
		if (data == null)
		{
			return;
		}
		if (m_Clips == null)
		{
			m_Clips = SpineCompactFormat.Unpack(data);
		}
		if (m_Clips == null)
		{
			return;
		}
		foreach (SpineCompactClipData clip in m_Clips)
		{
			if (clip != null && clip.Name == clipName)
			{
				m_ClipName = clipName;
				m_Current = clip;
				m_Time = 0f;
				m_LastEventTime = -1f;
				m_HasLastEventTime = true;
				Cache();
				if (initial || resetPose)
				{
					ResetPose();
				}
				Sample(0f);
				return;
			}
		}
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
				Play(m_ClipName);
			}
			if (m_Current == null)
			{
				return;
			}
		}
		m_Time += deltaTime;
		if (!m_Current.Loop && m_Current.Duration > 0f && m_Time > m_Current.Duration)
		{
			m_Time = m_Current.Duration;
		}
		Sample(m_Time);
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
		if (m_Current.Loop && m_Current.Duration > 0f)
		{
			time %= m_Current.Duration;
		}
		else if (!m_Current.Loop && time > m_Current.Duration)
		{
			time = m_Current.Duration;
		}
		Cache();
		BuildMeshes();
		for (int i = 0; i < m_Current.Bones.Length; i++)
		{
			ApplyBone(m_Current.Bones[i], time);
		}
		for (int i = 0; i < m_Current.Ears.Length; i++)
		{
			ApplyEar(m_Current.Ears[i], time);
		}
		for (int i = 0; i < m_Current.Followers.Length; i++)
		{
			ApplyFollower(m_Current.Followers[i], time);
		}
		for (int i = 0; i < m_Current.Slots.Length; i++)
		{
			ApplySlot(m_Current.Slots[i], time);
		}
		for (int i = 0; i < m_Current.Colors.Length; i++)
		{
			ApplyColor(m_Current.Colors[i], time);
		}
		DispatchEvents(m_HasLastEventTime ? m_LastEventTime : -1f, time);
		m_LastEventTime = time;
		m_HasLastEventTime = true;
	}

	private void ApplyBone(SpineCompactBoneTrack track, float time)
	{
		Transform transform = Find(track.Path);
		if (transform == null || track.Times == null || track.Times.Length == 0 || time < track.Times[0])
		{
			return;
		}
		if (track.Kind == 1)
		{
			float target = track.DataRotation + EvaluateAngle(track.Times, track.X, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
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
			float next = current + delta;
			m_BoneAngles[track.Path] = next;
			transform.localRotation = Quaternion.Euler(0f, 0f, next);
		}
		else if (track.Kind == 2)
		{
			float value = Evaluate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
			float targetX = track.DataScaleX * value;
			float targetY = track.DataScaleY * Evaluate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
			Vector3 scale = transform.localScale;
			scale.x += (targetX - scale.x);
			scale.y += (targetY - scale.y);
			transform.localScale = scale;
		}
		else
		{
			float targetX = EvaluateTranslate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time, track.DataX);
			float targetY = EvaluateTranslate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time, track.DataY);
			Vector3 position = transform.localPosition;
			position.x += (targetX - position.x);
			position.y += (targetY - position.y);
			transform.localPosition = position;
		}
	}

	private void ApplyEar(SpineCompactEarTrack track, float time)
	{
		Transform ear = Find(track.Path);
		Transform face = Find(track.FacePath);
		if (ear == null || face == null || track.Times == null || track.Times.Length == 0 || time < track.Times[0])
		{
			return;
		}
		if (track.Kind == 0)
		{
			float x = EvaluateTranslate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time, track.DataX);
			float y = EvaluateTranslate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time, track.DataY);
			Vector3 world = face.TransformPoint(new Vector3(x, y, 0f));
			ear.localPosition = ear.parent != null ? ear.parent.InverseTransformPoint(world) : world;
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
			float local = track.DataRotation + EvaluateAngle(track.Times, track.X, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
			ear.localRotation = Quaternion.Euler(0f, 0f, chain + local);
		}
		else
		{
			float x = track.DataScaleX * Evaluate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
			float y = track.DataScaleY * Evaluate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
			ear.localScale = new Vector3(x, y, 1f);
		}
	}

	private void ApplyFollower(SpineCompactFollowerTrack track, float time)
	{
		Transform transform = Find(track.Path);
		if (transform == null || track.Times == null || track.Times.Length == 0 || time < track.Times[0])
		{
			return;
		}
		Vector3 position = transform.localPosition;
		Vector3 scale = transform.localScale;
		if (track.HasX || track.HasY)
		{
			float targetX = EvaluateTranslate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time, track.DataX);
			float targetY = EvaluateTranslate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time, track.DataY);
			position.x += (targetX - position.x);
			position.y += (targetY - position.y);
			position.z = 0f;
		}
		if (track.HasScaleX || track.HasScaleY)
		{
			float targetX = track.DataScaleX * Evaluate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
			float targetY = track.DataScaleY * Evaluate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
			scale.x += (targetX - scale.x);
			scale.y += (targetY - scale.y);
		}
		if (track.HasScaleZ)
		{
			scale.z = track.DataScaleZ;
		}
		transform.localPosition = position;
		transform.localScale = scale;
		if (track.HasRotation)
		{
			float target = track.DataRotation + EvaluateAngle(track.Times, track.X, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
			float current = m_FollowerAngles.TryGetValue(track.Path, out float angle) ? angle : transform.localRotation.eulerAngles.z;
			float delta = target - current;
			while (delta > 180f)
			{
				delta -= 360f;
			}
			while (delta < -180f)
			{
				delta += 360f;
			}
			float next = current + delta;
			m_FollowerAngles[track.Path] = next;
			transform.localRotation = Quaternion.Euler(0f, 0f, next);
		}
	}

	private void ApplySlot(SpineCompactSlotTrack track, float time)
	{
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

	private void ApplyColor(SpineCompactColorTrack track, float time)
	{
		if (track.Times == null || track.Times.Length == 0 || time < track.Times[0])
		{
			return;
		}
		Color32 color = ColorAt(track, time);
		for (int i = 0; i < m_Renderers.Length; i++)
		{
			SpineBakedRenderer renderer = m_Renderers[i];
			if (renderer.SlotIndex == track.SlotIndex)
			{
				renderer.Color = color;
			}
		}
	}

	private Color32 ColorAt(SpineCompactColorTrack track, float time)
	{
		int index = Frame(track.Times, time);
		Color32 a = track.Colors[index];
		if (index + 1 >= track.Colors.Length)
		{
			return a;
		}
		Color32 b = track.Colors[index + 1];
		float percent = Percent(track.Times, index, time);
		float curve = CurvePercent(track.CurveTypes[index], track.CurveOffsets[index], m_Current.CurveCatalog, percent);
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
		for (int i = 0; i < m_Current.FollowerSetup.Length; i++)
		{
			SpineCompactTransformSetup setup = m_Current.FollowerSetup[i];
			Transform transform = Find(setup.Path);
			if (transform != null)
			{
				transform.localPosition = setup.Position;
				transform.localRotation = setup.Rotation;
				transform.localScale = setup.Scale;
				m_FollowerAngles[setup.Path] = transform.localRotation.eulerAngles.z;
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
		m_Renderers = GetComponentsInChildren<SpineBakedRenderer>(true);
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
		Tick(UnityEngine.Time.deltaTime);
	}
}
