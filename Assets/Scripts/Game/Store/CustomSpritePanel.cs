using UnityEngine;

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
			if (!hasChanged || pieces == null || pieceOffsets == null)
			{
				return;
			}
			float extraWidth = (width >= StretchStart) ? ((width - StretchStart) * StretchPerUnit) : 0f;
			float extraHeight = (height >= StretchStart) ? ((height - StretchStart) * StretchPerUnit) : 0f;
			if (pieces.Length > (int)Pieces.TopLeft && pieces[(int)Pieces.TopLeft] != null && pieceOffsets.Length > (int)Pieces.TopLeft)
			{
				pieces[(int)Pieces.TopLeft].localPosition = -Vector3.right * HalfWidth + Vector3.up * HalfHeight + pieceOffsets[(int)Pieces.TopLeft];
			}
			if (pieces.Length > (int)Pieces.Top && pieces[(int)Pieces.Top] != null && pieceOffsets.Length > (int)Pieces.Top)
			{
				pieces[(int)Pieces.Top].localPosition = Vector3.up * HalfHeight + pieceOffsets[(int)Pieces.Top];
			}
			if (pieces.Length > (int)Pieces.Top && pieces[(int)Pieces.Top] != null)
			{
				pieces[(int)Pieces.Top].localScale = Vector3.up + Vector3.right * (HalfWidth + extraWidth);
			}
			if (pieces.Length > (int)Pieces.TopRight && pieces[(int)Pieces.TopRight] != null && pieceOffsets.Length > (int)Pieces.TopRight)
			{
				pieces[(int)Pieces.TopRight].localPosition = Vector3.right * HalfWidth + Vector3.up * HalfHeight + pieceOffsets[(int)Pieces.TopRight];
			}
			if (pieces.Length > (int)Pieces.Right && pieces[(int)Pieces.Right] != null && pieceOffsets.Length > (int)Pieces.Right)
			{
				pieces[(int)Pieces.Right].localPosition = Vector3.right * HalfWidth + pieceOffsets[(int)Pieces.Right];
			}
			if (pieces.Length > (int)Pieces.Right && pieces[(int)Pieces.Right] != null)
			{
				pieces[(int)Pieces.Right].localScale = Vector3.up + Vector3.right * (HalfHeight + extraHeight);
			}
			if (pieces.Length > (int)Pieces.BottomRight && pieces[(int)Pieces.BottomRight] != null && pieceOffsets.Length > (int)Pieces.BottomRight)
			{
				pieces[(int)Pieces.BottomRight].localPosition = Vector3.right * HalfWidth - Vector3.up * HalfHeight + pieceOffsets[(int)Pieces.BottomRight];
			}
			if (pieces.Length > (int)Pieces.Bottom && pieces[(int)Pieces.Bottom] != null && pieceOffsets.Length > (int)Pieces.Bottom)
			{
				pieces[(int)Pieces.Bottom].localPosition = -Vector3.up * HalfHeight + pieceOffsets[(int)Pieces.Bottom];
			}
			if (pieces.Length > (int)Pieces.Bottom && pieces[(int)Pieces.Bottom] != null)
			{
				pieces[(int)Pieces.Bottom].localScale = Vector3.up + Vector3.right * (HalfWidth + extraWidth);
			}
			if (pieces.Length > (int)Pieces.BottomLeft && pieces[(int)Pieces.BottomLeft] != null && pieceOffsets.Length > (int)Pieces.BottomLeft)
			{
				pieces[(int)Pieces.BottomLeft].localPosition = -Vector3.right * HalfWidth - Vector3.up * HalfHeight + pieceOffsets[(int)Pieces.BottomLeft];
			}
			if (pieces.Length > (int)Pieces.Left && pieces[(int)Pieces.Left] != null && pieceOffsets.Length > (int)Pieces.Left)
			{
				pieces[(int)Pieces.Left].localPosition = -Vector3.right * HalfWidth + pieceOffsets[(int)Pieces.Left];
			}
			if (pieces.Length > (int)Pieces.Left && pieces[(int)Pieces.Left] != null)
			{
				pieces[(int)Pieces.Left].localScale = Vector3.up + Vector3.right * (HalfHeight + extraHeight);
			}
			if (pieces.Length > (int)Pieces.Center && pieces[(int)Pieces.Center] != null && pieceOffsets.Length > (int)Pieces.Center)
			{
				pieces[(int)Pieces.Center].localPosition = Vector3.zero + pieceOffsets[(int)Pieces.Center];
			}
			if (pieces.Length > (int)Pieces.Center && pieces[(int)Pieces.Center] != null)
			{
				pieces[(int)Pieces.Center].localScale = Vector3.right * (HalfWidth + extraWidth + CenterOverlap) + Vector3.up * (HalfHeight + extraHeight + CenterOverlap);
			}
			if (masks == null)
			{
				return;
			}
			if (masks.Length > 0 && masks[0] != null)
			{
				masks[0].localPosition = Vector3.right * (HalfWidth + MaskOffset) - Vector3.forward * MaskDepth;
			}
			if (masks.Length > 1 && masks[1] != null)
			{
				masks[1].localPosition = -Vector3.right * (HalfWidth + MaskOffset) - Vector3.forward * MaskDepth;
			}
		}

		public Transform[] pieces;

		public Vector3[] pieceOffsets;

		public Transform[] masks;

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
