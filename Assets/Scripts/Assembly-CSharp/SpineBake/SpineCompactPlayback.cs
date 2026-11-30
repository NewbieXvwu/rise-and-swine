using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Applies a compact parsed-timeline clip to the native bone hierarchy. The evaluation
/// uses the same interval search and CurveTimeline table lookup as Spine
/// 3.4.02; the wheel's compact follower tracks are expected to match the
/// original SkeletonUtilityBone writes bit-for-bit.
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

	[SerializeField]
	private bool m_Loop;

	private Dictionary<string, Transform> m_Transforms;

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

	public void Configure(TextAsset clip, string clipName, bool playAutomatically)
	{
		m_Clip = clip;
		m_ClipName = clipName;
		m_PlayAutomatically = playAutomatically;
		m_Current = null;
		m_Clips = null;
	}

	public void Play(string clipName)
	{
		if (m_Clip == null)
		{
			return;
		}
		if (m_Clips == null)
		{
			m_Clips = SpineCompactFormat.Unpack(m_Clip.bytes);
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
				m_HasLastEventTime = false;
				Sample(0f);
				return;
			}
		}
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
			time = Mathf.Repeat(time, m_Current.Duration);
		}
		Cache();
		BuildMeshes();
		for (int i = 0; i < m_Current.FollowerSetup.Length; i++)
		{
			SpineCompactTransformSetup setup = m_Current.FollowerSetup[i];
			Transform transform = Find(setup.Path);
			if (transform != null)
			{
				transform.localPosition = setup.Position;
				transform.localRotation = setup.Rotation;
				transform.localScale = setup.Scale;
			}
		}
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
		}
		for (int i = 0; i < m_Current.Bones.Length; i++)
		{
			ApplyBone(m_Current.Bones[i], time);
		}
		for (int i = 0; i < m_Current.Worlds.Length; i++)
		{
			ApplyWorld(m_Current.Worlds[i], time);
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
		float previous = m_HasLastEventTime ? m_LastEventTime : time;
		if (m_Current.Events != null && EventFired != null)
		{
			for (int i = 0; i < m_Current.Events.Length; i++)
			{
				SpineCompactEvent record = m_Current.Events[i];
				if (record.Time > previous && record.Time <= time)
				{
					EventFired(record);
				}
			}
		}
		m_LastEventTime = time;
		m_HasLastEventTime = true;
	}

	private void ApplyBone(SpineCompactBoneTrack track, float time)
	{
		Transform transform = Find(track.Path);
		if (transform == null || track.Times == null || track.Times.Length == 0)
		{
			return;
		}
		if (time < track.Times[0])
		{
			return;
		}
		float value = Evaluate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
		if (track.Kind == 1)
		{
			transform.localRotation = Quaternion.Euler(0f, 0f, value);
		}
		else if (track.Kind == 2)
		{
			float y = Evaluate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
			transform.localScale = new Vector3(value, y, 1f);
		}
		else
		{
			float y = Evaluate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
			transform.localPosition = new Vector3(value, y, 0f);
		}
	}

	private void ApplyWorld(SpineCompactWorldTrack track, float time)
	{
		Transform transform = Find(track.Path);
		if (transform == null || track.Times == null || track.Times.Length == 0 || time < track.Times[0])
		{
			return;
		}
		int index = Frame(track.Times, time);
		if (index < 0)
		{
			return;
		}
		float x = Lerp(track.X, index, time, track.Times);
		float y = Lerp(track.Y, index, time, track.Times);
		float rotation = Lerp(track.Rotation, index, time, track.Times);
		float sx = Lerp(track.ScaleX, index, time, track.Times);
		float sy = Lerp(track.ScaleY, index, time, track.Times);
		transform.localPosition = new Vector3(x, y, 0f);
		transform.localRotation = Quaternion.Euler(0f, 0f, rotation);
		transform.localScale = new Vector3(sx, sy, 1f);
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
		if (track.HasX) position.x = Evaluate(track.Times, track.X, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
		if (track.HasY) position.y = Evaluate(track.Times, track.Y, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
		if (track.HasScaleX) scale.x = Evaluate(track.Times, track.ScaleX, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
		if (track.HasScaleY) scale.y = Evaluate(track.Times, track.ScaleY, track.CurveTypes, track.CurveOffsets, m_Current.CurveCatalog, time);
		transform.localPosition = position;
		transform.localScale = scale;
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
		int index = Frame(track.Times, time);
		if (index < 0)
		{
			return;
		}
		Color32 color = ColorAt(track, index, time);
		for (int i = 0; i < m_Renderers.Length; i++)
		{
			SpineBakedRenderer renderer = m_Renderers[i];
			if (renderer.SlotIndex == track.SlotIndex)
			{
				renderer.Color = color;
				renderer.ApplyColor();
			}
		}
	}

	private Color32 ColorAt(SpineCompactColorTrack track, int index, float time)
	{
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

	/// <summary>
	/// The same lookup as CurveTimeline.GetCurvePercent. table[0] is the type
	/// and the remaining 18 floats are the 9 x/y knots.
	/// </summary>
	private static float CurvePercent(byte type, int offset, float[] catalog, float percent)
	{
		percent = Mathf.Clamp01(percent);
		if (type == 0)
		{
			return Mathf.Clamp01(percent);
		}
		if (type == 1)
		{
			return 0f;
		}
		float[] table = catalog;
		int i = offset * 19;
		float num = table[i];
		if (num == 0f)
		{
			return Mathf.Clamp01(percent);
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
			num2 = table[i];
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
					num5 = table[i - 2];
					num6 = table[i - 1];
				}
				return num6 + (table[i + 1] - num6) * (percent - num5) / (num2 - num5);
			}
			i += 2;
		}
		float num7 = table[i - 1];
		return num7 + (1f - num7) * (percent - num2) / (1f - num2);
	}

	private static float Evaluate(float[] times, float[] values, byte[] types, int[] offsets, float[] catalog, float time)
	{
		if (times == null || times.Length == 0)
		{
			return 0f;
		}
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

	private static float Lerp(float[] values, int index, float time, float[] times)
	{
		if (index + 1 >= values.Length)
		{
			return values[values.Length - 1];
		}
		float percent = Percent(times, index, time);
		return values[index] + (values[index + 1] - values[index]) * percent;
	}

	private static float Percent(float[] times, int index, float time)
	{
		return 1f - (time - times[index + 1]) / (times[index] - times[index + 1]);
	}

	/// <summary>The index of the last key at or before time, matching Spine's interval test.</summary>
	private static int Frame(float[] times, float time)
	{
		if (time < times[0])
		{
			return -1;
		}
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

	private static int StateIndex(float[] times, float time)
	{
		if (time < times[0])
		{
			return -1;
		}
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
		if (m_Current == null)
		{
			if (m_PlayAutomatically)
			{
				Play(m_ClipName);
			}
			return;
		}
		// The pilot capture and parity probe call Sample explicitly; this is
		// only the runtime Update-phase fallback. The clip clock is owned by
		// the caller once the consumer is migrated.
		m_Time += Time.deltaTime;
		if (m_Current.Duration > 0f && m_Time > m_Current.Duration)
		{
			m_Time = m_Loop && m_Current.Loop ? m_Time % m_Current.Duration : m_Current.Duration;
		}
		Sample(m_Time);
	}
}
