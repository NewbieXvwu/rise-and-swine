using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class NeatLayout : MonoBehaviour
	{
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
				int num = 0;
				for (int i = 0; i < transform.childCount; i++)
				{
					if (transform.GetChild(i).gameObject.activeSelf)
					{
						MeshRenderer[] componentsInChildren = transform.GetChild(i).GetComponentsInChildren<MeshRenderer>();
						for (int j = 0; j < componentsInChildren.Length; j++)
						{
							if (componentsInChildren[j].enabled)
							{
								num++;
								break;
							}
						}
					}
				}
				return num;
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
			MeshRenderer[] componentsInChildren = child.GetComponentsInChildren<MeshRenderer>();
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				if (componentsInChildren[i].enabled)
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
			int num = 0;
			for (int i = 0; i < transform.childCount; i++)
			{
				Transform child = transform.GetChild(i);
				if (IsActive(child) && child.gameObject.activeInHierarchy)
				{
					Vector2 v = new Vector2(horizontalGap, verticalGap);
					int num2 = num / RowMax;
					Align align = this.align;
					if (align != NeatLayout.Align.Middle)
					{
						if (align != NeatLayout.Align.Right)
						{
							if (align == NeatLayout.Align.Left)
							{
								v.y = verticalGap * (float)num2;
								v.x = horizontalGap * (float)num;
							}
						}
						else
						{
							v.y = verticalGap * (float)num2;
							v.x = -horizontalGap * (float)num;
						}
					}
					else
					{
						v.y *= -((float)num2 - (float)TotalRows / 2f);
						v.x *= (float)RowIndex(num) - (float)ObjectsInRow(num2) / 2f;
						v.y -= verticalGap / 2f;
						v.x += horizontalGap / 2f;
					}
					child.localPosition = v;
					num++;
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
		private int rowItems = 4;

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
