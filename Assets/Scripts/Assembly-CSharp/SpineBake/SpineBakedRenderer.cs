using UnityEngine;

/// <summary>
/// Runtime side of the Editor-only Spine baker. A baked attachment keeps its
/// untransformed vertices in the mesh asset; the clip animates the solved
/// affine matrix and this component writes the transformed vertices into a
/// per-instance mesh. A 2x2 Spine bone matrix can carry shear, which a Unity
/// Transform cannot, so the render branch is flattened here. A colour timeline
/// animates <see cref="m_Color"/> and is written into the same mesh.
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

	[SerializeField]
	private Color m_Color = Color.white;

	[SerializeField]
	private bool m_AnimateColor;

	[SerializeField]
	private float m_A = 1f;

	[SerializeField]
	private float m_B;

	[SerializeField]
	private float m_C;

	[SerializeField]
	private float m_D = 1f;

	[SerializeField]
	private float m_Tx;

	[SerializeField]
	private float m_Ty;

	private MeshFilter m_Filter;

	private Mesh m_Mesh;

	private Vector3[] m_SourceVertices;


	public Color Color
	{
		get => m_Color;
		set
		{
			m_Color = value;
			if (Application.isPlaying)
			{
				Apply();
			}
		}
	}

	/// <summary>
	/// Returns the vertices after the current matrix. This is read-only: it
	/// neither instantiates the mesh nor marks the object dirty, so the
	/// EditMode parity test can sample a preview scene without changing it.
	/// </summary>
	public Vector3[] GetDeformedVertices()
	{
		if (!EnsureSource())
		{
			return new Vector3[0];
		}
		var vertices = new Vector3[m_SourceVertices.Length];
		for (int i = 0; i < m_SourceVertices.Length; i++)
		{
			Vector3 v = m_SourceVertices[i];
			vertices[i] = new Vector3(m_A * v.x + m_B * v.y + m_Tx, m_C * v.x + m_D * v.y + m_Ty, 0f);
		}
		return vertices;
	}

	/// <summary>
	/// Returns the colour after the current colour curve, one entry per
	/// source vertex, or null when this attachment has no colour timeline.
	/// Like <see cref="GetDeformedVertices"/>, this is read-only.
	/// </summary>
	public Color32[] GetDeformedColors()
	{
		if (!m_AnimateColor || !EnsureSource())
		{
			return null;
		}
		var colors = new Color32[m_SourceVertices.Length];
		Color32 color = m_Color;
		for (int i = 0; i < colors.Length; i++)
		{
			colors[i] = color;
		}
		return colors;
	}

	/// <summary>Applies the current matrix and colour. Safe to call from tests.</summary>
	public void Apply()
	{
		Vector3[] vertices = GetDeformedVertices();
		if (vertices.Length == 0)
		{
			return;
		}
		if (m_Mesh == null)
		{
			Mesh source = m_Filter.sharedMesh;
			m_Mesh = Instantiate(source);
			m_Mesh.name = source.name + " (Baked)";
			m_Filter.sharedMesh = m_Mesh;
		}
		m_Mesh.vertices = vertices;
		m_Mesh.RecalculateBounds();
		Color32[] colors = GetDeformedColors();
		if (colors != null)
		{
			m_Mesh.colors32 = colors;
		}
	}

	private bool EnsureSource()
	{
		if (m_SourceVertices != null)
		{
			return true;
		}
		if (m_Filter == null)
		{
			m_Filter = GetComponent<MeshFilter>();
		}
		if (m_Filter == null || m_Filter.sharedMesh == null)
		{
			return false;
		}
		m_SourceVertices = m_Filter.sharedMesh.vertices;
		return true;
	}

	private void OnDidApplyAnimationProperties()
	{
		if (Application.isPlaying)
		{
			Apply();
		}
	}

	private void LateUpdate()
	{
		if (Application.isPlaying)
		{
			Apply();
		}
	}

	private void OnDestroy()
	{
		if (m_Mesh != null)
		{
			Destroy(m_Mesh);
		}
	}
}
