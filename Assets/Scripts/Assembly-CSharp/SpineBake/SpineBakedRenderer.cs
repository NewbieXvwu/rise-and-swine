using UnityEngine;

/// <summary>
/// Runtime side of the Editor-only Spine baker. The native bone hierarchy
/// carries the animation; this component only exposes the slot/attachment
/// identity, the animated slot colour and the shared or colour-owned mesh.
/// There is no per-attachment affine animation any more.
/// </summary>
[DisallowMultipleComponent]
public sealed class SpineBakedRenderer : MonoBehaviour
{
	/// <summary>Index in the source SkeletonData.</summary>
	public int SlotIndex;

	/// <summary>Slot name in the source SkeletonData.</summary>
	public string SlotName;

	/// <summary>Attachment name in the source SkeletonData, or null for the empty slot.</summary>
	public string AttachmentName;

	public int MeshIndex;

	/// <summary>State restored by Play before a clip's first key.</summary>
	public bool SetupEnabled = true;

	public Color SetupColor = Color.white;

	[SerializeField]
	private Color m_Color = Color.white;

	[SerializeField]
	private bool m_AnimateColor;

	private MeshFilter m_Filter;

	private Mesh m_ColorMesh;

	private Color32[] m_ColorBuffer;

	private bool m_ColorDirty;

	public bool AnimateColor
	{
		get => m_AnimateColor;
		set => m_AnimateColor = value;
	}

	public Color Color
	{
		get => m_Color;
		set
		{
			if (m_Color.r == value.r && m_Color.g == value.g && m_Color.b == value.b && m_Color.a == value.a)
			{
				return;
			}
			m_Color = value;
			m_ColorDirty = true;
		}
	}

	/// <summary>World-space vertices of the current shared mesh.</summary>
	public Vector3[] GetDeformedVertices()
	{
		MeshFilter filter = GetFilter();
		if (filter == null || filter.sharedMesh == null)
		{
			return new Vector3[0];
		}
		Vector3[] source = filter.sharedMesh.vertices;
		var vertices = new Vector3[source.Length];
		for (int i = 0; i < source.Length; i++)
		{
			vertices[i] = transform.TransformPoint(source[i]);
		}
		return vertices;
	}

	/// <summary>Colour after the current colour curve, one entry per vertex.</summary>
	public Color32[] GetDeformedColors()
	{
		MeshFilter filter = GetFilter();
		if (!m_AnimateColor || filter == null || filter.sharedMesh == null)
		{
			return null;
		}
		int count = filter.sharedMesh.vertexCount;
		var colors = new Color32[count];
		Color32 color = m_Color;
		for (int i = 0; i < count; i++)
		{
			colors[i] = color;
		}
		return colors;
	}

	/// <summary>Write the animated slot colour into a private mesh instance.</summary>
	public void ApplyColor()
	{
		if (!m_AnimateColor || (!m_ColorDirty && m_ColorMesh != null))
		{
			return;
		}
		MeshFilter filter = GetFilter();
		if (filter == null || filter.sharedMesh == null)
		{
			return;
		}
		if (m_ColorMesh == null)
		{
			m_ColorMesh = Instantiate(filter.sharedMesh);
			m_ColorMesh.name = filter.sharedMesh.name + " (Baked Colour)";
			filter.sharedMesh = m_ColorMesh;
		}
		int count = m_ColorMesh.vertexCount;
		if (m_ColorBuffer == null || m_ColorBuffer.Length != count)
		{
			m_ColorBuffer = new Color32[count];
		}
		Color32 color = m_Color;
		for (int i = 0; i < count; i++)
		{
			m_ColorBuffer[i] = color;
		}
		m_ColorMesh.colors32 = m_ColorBuffer;
		m_ColorDirty = false;
	}

	/// <summary>Marks the colour dirty; the next LateUpdate uploads once.</summary>
	public void SetColor(Color color)
	{
		Color = color;
	}

	private MeshFilter GetFilter()
	{
		if (m_Filter == null)
		{
			m_Filter = GetComponent<MeshFilter>();
		}
		return m_Filter;
	}

	private void LateUpdate()
	{
		if (Application.isPlaying)
		{
			ApplyColor();
		}
	}

	private void OnDestroy()
	{
		if (m_ColorMesh != null)
		{
			Destroy(m_ColorMesh);
		}
	}
}
