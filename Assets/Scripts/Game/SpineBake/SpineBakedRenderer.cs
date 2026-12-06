using UnityEngine;

namespace RiseAndSwine.SpineBake
{
	/// <summary>
	/// One drawn attachment (region or mesh) of a baked Spine skin: the skin, slot
	/// and attachment identity, the attachment colour and the atlas material.
	/// SpineCompactSkeleton draws it from its bone's world matrix as part of the
	/// skeleton's one mesh, so this object has no renderer.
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

		/// <summary>The skin that owns the attachment; empty on the pre-skin wheel pilot, which means "default".</summary>
		public string Skin;

		/// <summary>Bone path for mesh vertices; empty on the pre-matrix pilot assets.</summary>
		public string BonePath;

		/// <summary>Index of the attachment's unit quad in the clip file's geometry.</summary>
		public int MeshIndex;

		/// <summary>Whether this is the slot's setup attachment; only the pre-skin wheel pilot reads it.</summary>
		public bool SetupEnabled = true;

		/// <summary>The slot's setup colour (SlotData r, g, b, a).</summary>
		public Color SlotColor = Color.white;

		/// <summary>The region attachment's colour.</summary>
		public Color AttachmentColor = Color.white;

		/// <summary>The atlas page material the attachment is drawn with.</summary>
		public Material Material;
	}
}
