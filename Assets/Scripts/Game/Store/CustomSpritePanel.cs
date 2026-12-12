using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Store
{
	[ExecuteInEditMode]
	public class CustomSpritePanel : MonoBehaviour
	{
		// Width and height are clamped to this range, in pieces.
		private const float MinSize = 3f;

		private const float MaxSize = 100f;

		// From this size on, the edges and the centre stretch a little further.
		private const float StretchStart = 10f;

		private const float StretchPerUnit = 0.15f;

		// The centre overlaps the edges by this much.
		private const float CenterOverlap = 0.2f;

		// The masks sit this far outside the panel's sides, and in front of it.
		private const float MaskOffset = 8.2f;

		private const float MaskDepth = 5f;

		private float Width
		{
			get
			{
				return Mathf.Clamp(width, MinSize, MaxSize) - 1f;
			}
		}

		private float Height
		{
			get
			{
				return Mathf.Clamp(height, MinSize, MaxSize) - 1f;
			}
		}

		private float HalfWidth
		{
			get
			{
				return Width * 0.5f;
			}
		}

		private float HalfHeight
		{
			get
			{
				return Height * 0.5f;
			}
		}

		private void Enable()
		{
			UpdatePieces();
		}

		private void Update()
		{
			UpdatePieces();
		}

		private void UpdatePieces()
		{
			if (!hasChanged || m_pieces == null || m_pieceOffsets == null)
			{
				return;
			}
			float extraWidth = (width >= StretchStart) ? ((width - StretchStart) * StretchPerUnit) : 0f;
			float extraHeight = (height >= StretchStart) ? ((height - StretchStart) * StretchPerUnit) : 0f;
			if (m_pieces.Length > (int)Pieces.TopLeft && m_pieces[(int)Pieces.TopLeft] != null && m_pieceOffsets.Length > (int)Pieces.TopLeft)
			{
				m_pieces[(int)Pieces.TopLeft].localPosition = -Vector3.right * HalfWidth + Vector3.up * HalfHeight + m_pieceOffsets[(int)Pieces.TopLeft];
			}
			if (m_pieces.Length > (int)Pieces.Top && m_pieces[(int)Pieces.Top] != null && m_pieceOffsets.Length > (int)Pieces.Top)
			{
				m_pieces[(int)Pieces.Top].localPosition = Vector3.up * HalfHeight + m_pieceOffsets[(int)Pieces.Top];
			}
			if (m_pieces.Length > (int)Pieces.Top && m_pieces[(int)Pieces.Top] != null)
			{
				m_pieces[(int)Pieces.Top].localScale = Vector3.up + Vector3.right * (HalfWidth + extraWidth);
			}
			if (m_pieces.Length > (int)Pieces.TopRight && m_pieces[(int)Pieces.TopRight] != null && m_pieceOffsets.Length > (int)Pieces.TopRight)
			{
				m_pieces[(int)Pieces.TopRight].localPosition = Vector3.right * HalfWidth + Vector3.up * HalfHeight + m_pieceOffsets[(int)Pieces.TopRight];
			}
			if (m_pieces.Length > (int)Pieces.Right && m_pieces[(int)Pieces.Right] != null && m_pieceOffsets.Length > (int)Pieces.Right)
			{
				m_pieces[(int)Pieces.Right].localPosition = Vector3.right * HalfWidth + m_pieceOffsets[(int)Pieces.Right];
			}
			if (m_pieces.Length > (int)Pieces.Right && m_pieces[(int)Pieces.Right] != null)
			{
				m_pieces[(int)Pieces.Right].localScale = Vector3.up + Vector3.right * (HalfHeight + extraHeight);
			}
			if (m_pieces.Length > (int)Pieces.BottomRight && m_pieces[(int)Pieces.BottomRight] != null && m_pieceOffsets.Length > (int)Pieces.BottomRight)
			{
				m_pieces[(int)Pieces.BottomRight].localPosition = Vector3.right * HalfWidth - Vector3.up * HalfHeight + m_pieceOffsets[(int)Pieces.BottomRight];
			}
			if (m_pieces.Length > (int)Pieces.Bottom && m_pieces[(int)Pieces.Bottom] != null && m_pieceOffsets.Length > (int)Pieces.Bottom)
			{
				m_pieces[(int)Pieces.Bottom].localPosition = -Vector3.up * HalfHeight + m_pieceOffsets[(int)Pieces.Bottom];
			}
			if (m_pieces.Length > (int)Pieces.Bottom && m_pieces[(int)Pieces.Bottom] != null)
			{
				m_pieces[(int)Pieces.Bottom].localScale = Vector3.up + Vector3.right * (HalfWidth + extraWidth);
			}
			if (m_pieces.Length > (int)Pieces.BottomLeft && m_pieces[(int)Pieces.BottomLeft] != null && m_pieceOffsets.Length > (int)Pieces.BottomLeft)
			{
				m_pieces[(int)Pieces.BottomLeft].localPosition = -Vector3.right * HalfWidth - Vector3.up * HalfHeight + m_pieceOffsets[(int)Pieces.BottomLeft];
			}
			if (m_pieces.Length > (int)Pieces.Left && m_pieces[(int)Pieces.Left] != null && m_pieceOffsets.Length > (int)Pieces.Left)
			{
				m_pieces[(int)Pieces.Left].localPosition = -Vector3.right * HalfWidth + m_pieceOffsets[(int)Pieces.Left];
			}
			if (m_pieces.Length > (int)Pieces.Left && m_pieces[(int)Pieces.Left] != null)
			{
				m_pieces[(int)Pieces.Left].localScale = Vector3.up + Vector3.right * (HalfHeight + extraHeight);
			}
			if (m_pieces.Length > (int)Pieces.Center && m_pieces[(int)Pieces.Center] != null && m_pieceOffsets.Length > (int)Pieces.Center)
			{
				m_pieces[(int)Pieces.Center].localPosition = Vector3.zero + m_pieceOffsets[(int)Pieces.Center];
			}
			if (m_pieces.Length > (int)Pieces.Center && m_pieces[(int)Pieces.Center] != null)
			{
				m_pieces[(int)Pieces.Center].localScale = Vector3.right * (HalfWidth + extraWidth + CenterOverlap) + Vector3.up * (HalfHeight + extraHeight + CenterOverlap);
			}
			if (m_masks == null)
			{
				return;
			}
			if (m_masks.Length > 0 && m_masks[0] != null)
			{
				m_masks[0].localPosition = Vector3.right * (HalfWidth + MaskOffset) - Vector3.forward * MaskDepth;
			}
			if (m_masks.Length > 1 && m_masks[1] != null)
			{
				m_masks[1].localPosition = -Vector3.right * (HalfWidth + MaskOffset) - Vector3.forward * MaskDepth;
			}
		}

		[FormerlySerializedAs("pieces")]
		[SerializeField]
		private Transform[] m_pieces;
		public Transform[] PieceTransforms => m_pieces;

		[FormerlySerializedAs("pieceOffsets")]
		[SerializeField]
		private Vector3[] m_pieceOffsets;
		public Vector3[] PieceOffsets => m_pieceOffsets;

		[FormerlySerializedAs("masks")]
		[SerializeField]
		private Transform[] m_masks;
		public Transform[] Masks => m_masks;

		public float width = 2f;

		public float height = 2f;

		private bool hasChanged = true;

		private enum Pieces
		{
			TopLeft,
			Top,
			TopRight,
			Right,
			BottomRight,
			Bottom,
			BottomLeft,
			Left,
			Center
		}
	}
}
