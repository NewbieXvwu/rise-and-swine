using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class NeatLayout : MonoBehaviour
	{
		private const int DefaultRowItems = 4;

		private int TotalRows
		{
			get
			{
				return ActiveChildCount / (RowMax + 1) + 1;
			}
		}

		private int RowMax
		{
			get
			{
				if (!evenDistribution)
				{
					return rowItems;
				}
				if (ActiveChildCount < 2 * rowItems - 2)
				{
					return Mathf.CeilToInt((float)ActiveChildCount / 2f);
				}
				return rowItems;
			}
		}

		private int ActiveChildCount
		{
			get
			{
				int activeCount = 0;
				for (int childIndex = 0; childIndex < transform.childCount; childIndex++)
				{
					if (transform.GetChild(childIndex).gameObject.activeSelf)
					{
						MeshRenderer[] renderers = transform.GetChild(childIndex).GetComponentsInChildren<MeshRenderer>();
						for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
						{
							if (renderers[rendererIndex].enabled)
							{
								activeCount++;
								break;
							}
						}
					}
				}
				return activeCount;
			}
		}

		private int ObjectsInRow(int row)
		{
			return Mathf.Clamp(ActiveChildCount - row * RowMax, 0, RowMax);
		}

		private int RowIndex(int index)
		{
			return index % RowMax;
		}

		private bool IsActive(Transform child)
		{
			MeshRenderer[] renderers = child.GetComponentsInChildren<MeshRenderer>();
			for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
			{
				if (renderers[rendererIndex].enabled)
				{
					return true;
				}
			}
			return false;
		}

		private void Start()
		{
			OrganizeChildren();
		}

		private void OnEnable()
		{
			OrganizeChildren();
		}

		private void OrganizeChildren()
		{
			int placedIndex = 0;
			for (int childIndex = 0; childIndex < transform.childCount; childIndex++)
			{
				Transform child = transform.GetChild(childIndex);
				if (IsActive(child) && child.gameObject.activeInHierarchy)
				{
					Vector2 position = new Vector2(horizontalGap, verticalGap);
					int row = placedIndex / RowMax;
					Align align = this.align;
					if (align != NeatLayout.Align.Middle)
					{
						if (align != NeatLayout.Align.Right)
						{
							if (align == NeatLayout.Align.Left)
							{
								position.y = verticalGap * (float)row;
								position.x = horizontalGap * (float)placedIndex;
							}
						}
						else
						{
							position.y = verticalGap * (float)row;
							position.x = -horizontalGap * (float)placedIndex;
						}
					}
					else
					{
						position.y *= -((float)row - (float)TotalRows / 2f);
						position.x *= (float)RowIndex(placedIndex) - (float)ObjectsInRow(row) / 2f;
						position.y -= verticalGap / 2f;
						position.x += horizontalGap / 2f;
					}
					child.localPosition = position;
					placedIndex++;
				}
			}
		}

		[SerializeField]
		private Align align;

		[SerializeField]
		private float horizontalGap;

		[SerializeField]
		private float verticalGap;

		[SerializeField]
		private int rowItems = DefaultRowItems;

		[SerializeField]
		private bool evenDistribution;

		public enum Align
		{
			Left,
			Right,
			Middle
		}
	}
}
