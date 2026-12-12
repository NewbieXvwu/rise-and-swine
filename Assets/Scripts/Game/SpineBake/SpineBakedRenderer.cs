using UnityEngine;
using UnityEngine.Serialization;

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
		[FormerlySerializedAs("SlotName")]
		[SerializeField]
		private string m_slotName;

		/// <summary>The attachment's own name (not its skin key).</summary>
		public string AttachmentName;

		/// <summary>The skin that owns the attachment; empty on the pre-skin wheel pilot, which means "default".</summary>
		[FormerlySerializedAs("Skin")]
		[SerializeField]
		private string m_skin;
		public string Skin => m_skin;

		/// <summary>Bone path for mesh vertices; empty on the pre-matrix pilot assets.</summary>
		[FormerlySerializedAs("BonePath")]
		[SerializeField]
		private string m_bonePath;
		public string BonePath => m_bonePath;

		/// <summary>Index of the attachment's unit quad in the clip file's geometry.</summary>
		[FormerlySerializedAs("MeshIndex")]
		[SerializeField]
		private int m_meshIndex;
		public int MeshIndex => m_meshIndex;

		/// <summary>Whether this is the slot's setup attachment; only the pre-skin wheel pilot reads it.</summary>
		[FormerlySerializedAs("SetupEnabled")]
		[SerializeField]
		private bool m_setupEnabled = true;
		public bool SetupEnabled => m_setupEnabled;

		/// <summary>The slot's setup colour (SlotData r, g, b, a).</summary>
		[FormerlySerializedAs("SlotColor")]
		[SerializeField]
		private Color m_slotColor = Color.white;
		public Color SlotColor => m_slotColor;

		/// <summary>The region attachment's colour.</summary>
		[FormerlySerializedAs("AttachmentColor")]
		[SerializeField]
		private Color m_attachmentColor = Color.white;
		public Color AttachmentColor => m_attachmentColor;

		/// <summary>The atlas page material the attachment is drawn with.</summary>
		public Material Material;
	}
}
