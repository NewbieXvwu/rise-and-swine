using UnityEngine;

/// <summary>
/// One region attachment of a baked Spine slot: the slot/attachment identity,
/// the setup state, the attachment colour and the atlas material. The Transform
/// places the attachment's quad under its bone; SpineCompactSkeleton draws it
/// as part of the skeleton's one mesh, so this object has no renderer.
/// </summary>
[DisallowMultipleComponent]
public sealed class SpineBakedRenderer : MonoBehaviour
{
	/// <summary>Index in the source SkeletonData.</summary>
	public int SlotIndex;

	/// <summary>Slot name in the source SkeletonData.</summary>
	public string SlotName;

	/// <summary>The attachment's own name (not its skin key).</summary>
	public string AttachmentName;

	/// <summary>Bone path for mesh vertices; empty on the pre-matrix pilot assets.</summary>
	public string BonePath;

	/// <summary>Index of the attachment's unit quad in the clip file's geometry.</summary>
	public int MeshIndex;

	/// <summary>Whether this is the slot's setup attachment.</summary>
	public bool SetupEnabled = true;

	/// <summary>The slot's setup colour (SlotData r, g, b, a).</summary>
	public Color SlotColor = Color.white;

	/// <summary>The region attachment's colour.</summary>
	public Color AttachmentColor = Color.white;

	/// <summary>The atlas page material the attachment is drawn with.</summary>
	public Material Material;
}
