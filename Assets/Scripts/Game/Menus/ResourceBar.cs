using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.Menus
{
	public class ResourceBar : WPFMonoBehaviour
	{
		internal static ResourceBar Existing => instance;

		public static ResourceBar Instance
		{
			get
			{
				if (ResourceBar.instance == null)
				{
					Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_resourceBar);
				}
				return ResourceBar.instance;
			}
		}

		private void Awake()
		{
			if (ResourceBar.instance != null)
			{
				Destroy(gameObject);
				return;
			}
			ResourceBar.instance = this;
			DontDestroyOnLoad(gameObject);
			leftItems = transform.Find("Left");
			rightItems = transform.Find("Right");
			locked = new Dictionary<Item, bool>
			{
				{
					ResourceBar.Item.PlayerProgress,
					false
				},
				{
					ResourceBar.Item.Scrap,
					false
				},
				{
					ResourceBar.Item.SnoutCoin,
					false
				},
				{
					ResourceBar.Item.StarCounter,
					false
				}
			};
			pending = new Dictionary<Item, Tuple<bool, bool>>
			{
				{
					ResourceBar.Item.PlayerProgress,
					new Tuple<bool, bool>(IsItemActive(ResourceBar.Item.PlayerProgress), IsItemEnabled(ResourceBar.Item.PlayerProgress))
				},
				{
					ResourceBar.Item.Scrap,
					new Tuple<bool, bool>(IsItemActive(ResourceBar.Item.Scrap), IsItemEnabled(ResourceBar.Item.Scrap))
				},
				{
					ResourceBar.Item.SnoutCoin,
					new Tuple<bool, bool>(IsItemActive(ResourceBar.Item.SnoutCoin), IsItemEnabled(ResourceBar.Item.SnoutCoin))
				},
				{
					ResourceBar.Item.StarCounter,
					new Tuple<bool, bool>(IsItemActive(ResourceBar.Item.StarCounter), IsItemEnabled(ResourceBar.Item.StarCounter))
				}
			};
			ShowItem(ResourceBar.Item.SnoutCoin, false, true);
			ShowItem(ResourceBar.Item.Scrap, false, true);
			ShowItem(ResourceBar.Item.PlayerProgress, false, true);
			ShowItem(ResourceBar.Item.StarCounter, false, true);
			SceneManager.sceneLoaded += OnSceneLoaded;
		}

		private void OnDestroy()
		{
			SceneManager.sceneLoaded -= OnSceneLoaded;
		}

		private void UpdateLayout()
		{
			if (WPFMonoBehaviour.hudCamera)
			{
				transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.up * WPFMonoBehaviour.hudCamera.orthographicSize + Vector3.forward * 1f;
			}
			float num = 0f;
			if (leftItems != null)
			{
				for (int i = 0; i < leftItems.childCount; i++)
				{
					Transform child = leftItems.GetChild(i);
					if (child.gameObject.activeInHierarchy)
					{
						ResourceBarItem component = child.GetComponent<ResourceBarItem>();
						if (component != null)
						{
							num += component.PaddingLeft;
							component.SetHorizontalPosition(num);
							num += component.PaddingRight;
						}
					}
				}
			}
			num = 0f;
			if (rightItems != null)
			{
				for (int j = rightItems.childCount - 1; j >= 0; j--)
				{
					Transform child2 = rightItems.GetChild(j);
					if (child2.gameObject.activeInHierarchy)
					{
						ResourceBarItem component2 = child2.GetComponent<ResourceBarItem>();
						if (component2 != null)
						{
							num -= component2.PaddingRight;
							component2.SetHorizontalPosition(num);
							num -= component2.PaddingLeft;
						}
					}
				}
			}
		}

		public bool IsItemActive(Item itemToShow)
		{
			if (locked[itemToShow])
			{
				return pending[itemToShow].Item1;
			}
			return items != null && itemToShow < (Item)items.Length && items[(int)itemToShow] != null && items[(int)itemToShow].IsShowing;
		}

		public bool IsItemEnabled(Item itemToShow)
		{
			if (locked[itemToShow])
			{
				return pending[itemToShow].Item2;
			}
			return items != null && itemToShow < (Item)items.Length && items[(int)itemToShow] != null && items[(int)itemToShow].IsEnabled;
		}

		public void ShowItem(Item itemToShow, bool showItem, bool enableItem = true)
		{
			if (locked[itemToShow])
			{
				pending[itemToShow].Item1 = showItem;
				pending[itemToShow].Item2 = enableItem;
			}
			else if (items != null && itemToShow < (Item)items.Length && items[(int)itemToShow] != null)
			{
				items[(int)itemToShow].SetItem(showItem, enableItem);
			}
		}

		public void LockItem(Item item, bool showItem, bool enableItem, bool revertable)
		{
			if (locked[item])
			{
				return;
			}
			pending[item].Item1 = ((!revertable) ? showItem : IsItemActive(item));
			pending[item].Item2 = ((!revertable) ? enableItem : IsItemEnabled(item));
			ShowItem(item, showItem, enableItem);
			locked[item] = true;
		}

		public void ReleaseItem(Item item)
		{
			if (!locked[item])
			{
				return;
			}
			locked[item] = false;
			ShowItem(item, pending[item].Item1, pending[item].Item2);
		}

		private void OnSceneLoaded(Scene scene, LoadSceneMode loadSceneMode)
		{
			UpdateLayout();
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			ResourceBar.instance = null;
		}

		private static ResourceBar instance;

		public ResourceBarItem[] items;

		private Transform leftItems;

		private Transform rightItems;

		private Dictionary<Item, bool> locked;

		private Dictionary<Item, Tuple<bool, bool>> pending;

		public enum Item
		{
			SnoutCoin,
			Scrap,
			PlayerProgress,
			StarCounter
		}
	}
}
