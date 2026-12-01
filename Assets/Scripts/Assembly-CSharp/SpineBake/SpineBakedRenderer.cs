using UnityEngine;

/// <summary>
/// One region attachment of a baked Spine slot. The native bone hierarchy
/// carries the animation; this component holds the slot/attachment identity,
/// the setup state and the attachment colour that SpineCompactSkeleton combines
/// with the animated slot colour. Whether the attachment is the slot's current
/// one is the MeshRenderer's forceRenderingOff; `enabled` is left to consumers,
/// who toggle it as they toggled the skeleton's single MeshRenderer.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class SpineBakedRenderer : MonoBehaviour
{
	/// <summary>Index in the source SkeletonData.</summary>
	public int SlotIndex;

	/// <summary>Slot name in the source SkeletonData.</summary>
	public string SlotName;

	/// <summary>The attachment's own name (not its skin key).</summary>
	public string AttachmentName;

	public int MeshIndex;

	/// <summary>Whether this is the slot's setup attachment.</summary>
	public bool SetupEnabled = true;

	/// <summary>The slot's setup colour (SlotData r, g, b, a).</summary>
	public Color SlotColor = Color.white;

	/// <summary>The region attachment's colour.</summary>
	public Color AttachmentColor = Color.white;

	/// <summary>
	/// Whether the vertex colour can differ from opaque white, so the renderer
	/// needs its own mesh copy; otherwise it draws the shared quad.
	/// </summary>
	[SerializeField]
	private bool m_AnimateColor;

	private MeshFilter m_Filter;

	private Mesh m_ColorMesh;

	private Color32[] m_ColorBuffer;

	private Color32 m_VertexColor = new Color32(255, 255, 255, 255);

	private bool m_ColorDirty = true;

	public bool AnimateColor
	{
		get => m_AnimateColor;
		set => m_AnimateColor = value;
	}

	/// <summary>The last vertex colour SpineCompactSkeleton computed.</summary>
	public Color32 VertexColor => m_VertexColor;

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

	/// <summary>Stores the vertex colour and, when upload is set, writes it into a private mesh copy.</summary>
	public void SetVertexColor(Color32 color, bool upload)
	{
		if (color.r != m_VertexColor.r || color.g != m_VertexColor.g || color.b != m_VertexColor.b || color.a != m_VertexColor.a)
		{
			m_VertexColor = color;
			m_ColorDirty = true;
		}
		if (!upload || !m_ColorDirty)
		{
			return;
		}
		MeshFilter filter = GetFilter();
		if (filter == null || filter.sharedMesh == null)
		{
			return;
		}
		if (m_ColorMesh == null || filter.sharedMesh != m_ColorMesh)
		{
			ReleaseColorMesh();
			m_ColorMesh = Instantiate(filter.sharedMesh);
			m_ColorMesh.name = filter.sharedMesh.name + " (Baked Colour)";
			filter.sharedMesh = m_ColorMesh;
		}
		int count = m_ColorMesh.vertexCount;
		if (m_ColorBuffer == null || m_ColorBuffer.Length != count)
		{
			m_ColorBuffer = new Color32[count];
		}
		for (int i = 0; i < count; i++)
		{
			m_ColorBuffer[i] = m_VertexColor;
		}
		m_ColorMesh.colors32 = m_ColorBuffer;
		m_ColorDirty = false;
	}

	public void ReleaseColorMesh()
	{
		if (m_ColorMesh == null)
		{
			return;
		}
		if (Application.isPlaying)
		{
			Destroy(m_ColorMesh);
		}
		else
		{
			DestroyImmediate(m_ColorMesh);
		}
		m_ColorMesh = null;
		m_ColorDirty = true;
	}

	private MeshFilter GetFilter()
	{
		if (m_Filter == null)
		{
			m_Filter = GetComponent<MeshFilter>();
		}
		return m_Filter;
	}

	private void OnEnable()
	{
		// forceRenderingOff is not serialized. In Edit mode show the setup
		// attachment; in Play mode the player owns it from its Awake on.
		if (!Application.isPlaying)
		{
			MeshRenderer mesh = GetComponent<MeshRenderer>();
			if (mesh != null)
			{
				mesh.forceRenderingOff = !SetupEnabled;
			}
		}
	}

	private void OnDestroy()
	{
		ReleaseColorMesh();
	}
}
