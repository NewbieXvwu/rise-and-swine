using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Construction
{
	public class PartSelector : WPFMonoBehaviour, WidgetListener
	{
		public int UsedRows
		{
			get
			{
				return m_partButtonScrollList.UsedRows;
			}
		}

		public void SetMaxRows(int rows)
		{
			m_partButtonScrollList.SetMaxRows(rows);
		}

		public void SetConstructionUI(ConstructionUI constructionUI)
		{
			m_constructionUI = constructionUI;
		}

		public GameObject FindPartButton(ConstructionUI.PartDesc partDesc)
		{
			return m_partButtonScrollList.FindButton(partDesc);
		}

		public void SetSelection(ConstructionUI.PartDesc targetObject)
		{
			if (WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.AutoBuilding)
			{
				m_partButtonScrollList.SetSelection(targetObject);
			}
		}

		public void Select(Widget widget, object targetObject)
		{
			if (m_constructionUI && WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.AutoBuilding && WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.SuperAutoBuilding)
			{
				m_constructionUI.SelectPart((ConstructionUI.PartDesc)targetObject);
			}
		}

		public void StartDrag(Widget widget, object targetObject)
		{
			if (m_constructionUI && WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.AutoBuilding && WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.SuperAutoBuilding)
			{
				m_constructionUI.StartDrag((ConstructionUI.PartDesc)targetObject);
			}
		}

		public void CancelDrag(Widget widget, object targetObject)
		{
			if (m_constructionUI)
			{
				m_constructionUI.CancelDrag((ConstructionUI.PartDesc)targetObject);
			}
		}

		public void Drop(Widget widget, Vector3 dropPosition, object targetObject)
		{
		}

		public void SetParts(List<ConstructionUI.PartDesc> partDescs)
		{
			m_partDescriptors = new List<ConstructionUI.PartDesc>(partDescs);
			foreach (ConstructionUI.PartDesc partDesc in m_partDescriptors)
			{
				partDesc.sortKey = m_partOrder[partDesc.part.Id];
			}
			m_partDescriptors.Sort(new PartSelector.PartDescOrder(WPFMonoBehaviour.gameData));
			CreatePartList(false);
		}

		public void ResetSelection()
		{
			m_partButtonScrollList.ResetSelection();
		}

		private void Awake()
		{
			m_partButtonScrollList = transform.Find("ScrollList").GetComponent<ExtendedScrollList>();
			m_partButtonScrollList.SetListener(this);
			if (Singleton<BuildCustomizationLoader>.Instance.IsHDVersion)
			{
				m_partButtonScrollList.SetMaxRows(2);
			}
			else
			{
				m_partButtonScrollList.SetButtonScale(1.5f);
				transform.Translate(new Vector3(0f, 0.5f, 0f));
			}
			ReadPartOrder();
			if (!WPFMonoBehaviour.levelManager)
			{
				CreateTestPartList();
			}
			EventManager.Connect<CustomizePartUI.PartCustomizationEvent>(this, new EventManager.OnEvent<CustomizePartUI.PartCustomizationEvent>(OnPartCustomized));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect<CustomizePartUI.PartCustomizationEvent>(new EventManager.OnEvent<CustomizePartUI.PartCustomizationEvent>(OnPartCustomized));
		}

		private void OnPartCustomized(CustomizePartUI.PartCustomizationEvent data)
		{
			if (m_partDescriptors == null)
			{
				return;
			}
			foreach (ConstructionUI.PartDesc partDesc in m_partDescriptors)
			{
				if (partDesc.part.Id == data.customizedPart)
				{
					partDesc.part = WPFMonoBehaviour.gameData.GetCustomPart(partDesc.part.Id, data.customPartIndex);
					GameObject gameObject = partDesc.part.m_constructionIconSprite.gameObject;
					partDesc.part.customPartIndex = data.customPartIndex;
					if (partDesc.currentPartIcon != null && gameObject != null)
					{
						GameObject gameObject2 = Instantiate<GameObject>(gameObject);
						gameObject2.transform.parent = partDesc.currentPartIcon.parent;
						gameObject2.transform.localScale = new Vector3(1.75f, 1.75f, 1f);
						gameObject2.transform.localPosition = new Vector3(0f, 0f, -0.5f);
						ConstructionUI.SetSortingOrder(gameObject2, 1, string.Empty);
						Destroy(partDesc.currentPartIcon.gameObject);
						partDesc.currentPartIcon = gameObject2.transform;
						if (partDesc.currentPartIcon.parent != null && partDesc.currentPartIcon.parent.GetComponent<DraggableButton>() != null)
						{
							partDesc.currentPartIcon.parent.GetComponent<DraggableButton>().Icon = gameObject2;
						}
					}
				}
			}
		}

		private void Start()
		{
		}

		private void LateUpdate()
		{
			Vector3 position = m_toolboxControl.position;
			if (m_partButtonScrollList.LeftButton.transform.position.y > position.y)
			{
				position.y = m_partButtonScrollList.LeftButton.transform.position.y;
				m_toolboxControl.position = position;
			}
			position = m_partListControl.position;
			if (m_partButtonScrollList.RightButton.transform.position.y > position.y)
			{
				position.y = m_partButtonScrollList.RightButton.transform.position.y;
				m_partListControl.position = position;
			}
		}

		// Each name of PartOrder.bytes is matched against the old enum names of
		// the parts with a prefab, first prefab first, as before; a name without
		// one (JetEngine) is keyed None, as it was Unknown, and still takes its
		// place in the numbering. A name that is no part at all logs an error.
		private void ReadPartOrder()
		{
			m_partOrder.Clear();
			string text = m_gameData.m_partOrderList.text;
			char[] separator = new char[]
			{
				'\n'
			};
			string[] array = text.Split(separator);
			int num = 0;
			foreach (string text2 in array)
			{
				string text3 = text2.Trim();
				if (text3 != string.Empty)
				{
					ResourceId key = ResourceId.None;
					foreach (GameObject gameObject in m_gameData.m_parts)
					{
						ResourceId partId = gameObject.GetComponent<BasePart>().Id;
						if (LegacyPartIds.SaveName(partId) == text3)
						{
							key = partId;
							break;
						}
					}
					if (key == ResourceId.None && !IsLegacyPartName(text3))
					{
						Debug.LogError("PartSelector: '" + text3 + "' in the part order list is not a part.");
					}
					m_partOrder[key] = num;
					num++;
				}
			}
		}

		private static bool IsLegacyPartName(string name)
		{
			foreach (LegacyPartIds.Row row in LegacyPartIds.InLegacyOrder)
			{
				if (row.SaveName == name)
				{
					return true;
				}
			}
			return false;
		}

		private void CreatePartList(bool handleDragIcons)
		{
			m_partButtonScrollList.Clear();
			foreach (ConstructionUI.PartDesc partDesc in m_partDescriptors)
			{
				BasePart part = partDesc.part;
				GameObject gameObject = part.m_constructionIconSprite.gameObject;
				bool flag = true;
				int num = 0;
				int num2 = 0;
				int num3 = GameProgress.GetAllStars() + GameProgress.GetRaceLevelUnlockedStars();
				bool flag2 = false;
				if (WPFMonoBehaviour.levelManager && WPFMonoBehaviour.levelManager.IsRaceLevel && WPFMonoBehaviour.levelManager.CurrentGameMode is BaseGameMode)
				{
					string currentLevelIdentifier = Singleton<GameManager>.Instance.CurrentLevelIdentifier;
					RaceLevels.LevelUnlockablePartsData levelUnlockableData = WPFMonoBehaviour.gameData.m_raceLevels.GetLevelUnlockableData(currentLevelIdentifier);
					if (levelUnlockableData != null)
					{
						foreach (RaceLevels.UnlockableTier unlockableTier in levelUnlockableData.m_tiers)
						{
							if (LegacyPartIds.ToId(unlockableTier.m_part) == part.Id)
							{
								if (num3 < unlockableTier.m_starLimit)
								{
									flag = false;
									num = Mathf.Max(unlockableTier.m_starLimit - num3, 0);
									num2 = unlockableTier.m_starLimit;
									if (m_unlockPartTierDialog == null)
									{
										m_unlockPartTierDialog = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_unlockPartTierDialog).GetComponent<UnlockRoadHogsParts>();
										m_unlockPartTierDialog.transform.position = WPFMonoBehaviour.hudCamera.transform.position + new Vector3(0f, 0f, 10f);
										m_unlockPartTierDialog.Close();
										m_unlockPartTierDialog.onOpen += delegate ()
										{
											m_constructionUI.DisableFunctionality = true;
										};
										m_unlockPartTierDialog.onClose += delegate ()
										{
											m_constructionUI.DisableFunctionality = false;
										};
									}
								}
								else if (!GameProgress.GetRaceLevelPartUnlocked(currentLevelIdentifier, part.m_partType.ToString()))
								{
									GameProgress.SetRaceLevelPartUnlocked(currentLevelIdentifier, part.m_partType.ToString(), true);
									flag2 = true;
								}
								break;
							}
						}
					}
				}
				GameObject original = (!flag) ? m_unavailablePartButtonPrefab : m_partButtonPrefab;
				GameObject gameObject2 = Instantiate<GameObject>(original);
				gameObject2.transform.parent = m_partButtonScrollList.transform;
				ConstructionUI.SetSortingOrder(gameObject2, 1, string.Empty);
				if (flag)
				{
					gameObject2.GetComponent<DraggableButton>().DragObject = partDesc;
					if (handleDragIcons)
					{
						gameObject2.GetComponent<DraggableButton>().DragIconPrefab = gameObject;
					}
					gameObject2.GetComponent<DraggableButton>().DragIconScale = 1.75f;
					Transform transform = gameObject2.transform.Find("PartCount");
					transform.GetComponent<TextMeshPro>().text = (partDesc.maxCount - partDesc.useCount).ToString();
					transform.GetComponent<PartCounter>().m_partType = partDesc.part.m_partType;
					transform.GetComponent<Renderer>().sortingOrder = 1;
				}
				else
				{
					Transform transform2 = gameObject2.transform.Find("Starlimit");
					transform2.GetComponent<TextMeshPro>().text = num.ToString();
					transform2.GetComponent<Renderer>().sortingOrder = 1;
					int productPrice = Singleton<VirtualCatalogManager>.Instance.GetProductPrice("road_hogs_star_unlock");
					if (productPrice > 0 && !Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
					{
						int totalCost = (num2 - num3) * productPrice;
						AddUnlockStarTierPopup(gameObject2.GetComponent<UnavailablePartButton>(), m_unlockPartTierDialog, num2, num3, totalCost, () => GameProgress.SnoutCoinCount() >= totalCost);
					}
				}
				GameObject gameObject3 = Instantiate<GameObject>(gameObject);
				gameObject3.transform.parent = gameObject2.transform;
				gameObject3.transform.localScale = new Vector3(1.75f, 1.75f, 1f);
				gameObject3.transform.localPosition = new Vector3(0f, 0f, -0.5f);
				ConstructionUI.SetSortingOrder(gameObject3, 1, string.Empty);
				partDesc.currentPartIcon = gameObject3.transform;
				if (flag)
				{
					gameObject2.GetComponent<DraggableButton>().Icon = gameObject3;
					if (flag2)
					{
						GameObject gameObject4 = Instantiate<GameObject>(m_animatedUnlockLockPrefab);
						gameObject4.transform.parent = gameObject2.transform;
						gameObject4.transform.localPosition = new Vector3(0f, 0.6f, -1f);
					}
				}
				m_partButtonScrollList.AddButton(gameObject2.GetComponent<Widget>());
			}
			foreach (ConstructionUI.PartDesc partDesc2 in m_partDescriptors)
			{
				if (partDesc2 != null && !(partDesc2.part == null))
				{
					int lastUsedPartIndex = CustomizationManager.GetLastUsedPartIndex(partDesc2.part.m_partType);
					if (lastUsedPartIndex > 0)
					{
						OnPartCustomized(new CustomizePartUI.PartCustomizationEvent(partDesc2.part.Id, lastUsedPartIndex));
					}
				}
			}
		}

		private void CreateTestPartList()
		{
			m_partDescriptors = new List<ConstructionUI.PartDesc>();
			foreach (GameObject gameObject in m_gameData.m_parts)
			{
				ConstructionUI.PartDesc partDesc = new ConstructionUI.PartDesc();
				partDesc.part = gameObject.GetComponent<BasePart>();
				partDesc.sortKey = m_partOrder[gameObject.GetComponent<BasePart>().Id];
				partDesc.maxCount = UnityEngine.Random.Range(0, 20);
				m_partDescriptors.Add(partDesc);
			}
			m_partDescriptors.Sort(new PartSelector.PartDescOrder(WPFMonoBehaviour.gameData));
			CreatePartList(true);
		}

		public void AddUnlockStarTierPopup(UnavailablePartButton button, UnlockRoadHogsParts dialog, int tier, int currentStars, int cost, Func<bool> requirements)
		{
			if (button == null || dialog == null)
			{
				return;
			}
			button.OnPress = (Action)Delegate.Combine(button.OnPress, new Action(delegate ()
			{
				dialog.Cost = string.Format("[snout] {0}", cost);
				dialog.ShowConfirmEnabled = (() => true);
				dialog.SetOnConfirm(delegate
				{
					if (requirements() && GameProgress.UseSnoutCoins(cost))
					{
						int num = tier - currentStars;
						GameProgress.AddRaceLevelUnlockedStars(num);
						Dictionary<string, string> data = new Dictionary<string, string>
						{
							{
								"Item_name",
								"Snout Coin"
							},
							{
								"Type_of_item",
								"currency"
							},
							{
								"Amount",
								string.Format("{0}", cost)
							},
							{
								"Type_of_use",
								"Unlock Race Level Stars"
							},
							{
								"Screen",
								"Race Level"
							},
							{
								"Level",
								Singleton<GameManager>.Instance.CurrentLevelIdentifier
							},
							{
								"Unlocked_star_count",
								string.Format("{0}", num)
							}
						};
						Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinUse);
						CreatePartList(false);
						dialog.Close();
					}
					else if (!requirements())
					{
						dialog.Close();
						NotEnoughCoinsPopup.Show();
					}
					else
					{
						dialog.Close();
					}
				});
				dialog.Open();
			}));
		}

		public GameObject m_partButtonPrefab;

		[FormerlySerializedAs("m_partUnavailableButtonPrefab")]
		public GameObject m_unavailablePartButtonPrefab;

		[FormerlySerializedAs("m_partUnlockAnimatedLock")]
		public GameObject m_animatedUnlockLockPrefab;

		public GameData m_gameData;

		[FormerlySerializedAs("m_toolBox")]
		public Transform m_toolboxControl;

		[FormerlySerializedAs("m_partList")]
		public Transform m_partListControl;

		private ExtendedScrollList m_partButtonScrollList;

		private List<ConstructionUI.PartDesc> m_partDescriptors;

		private ConstructionUI m_constructionUI;

		// Only looked up, never enumerated.
		private Dictionary<ResourceId, int> m_partOrder = new Dictionary<ResourceId, int>();

		private UnlockRoadHogsParts m_unlockPartTierDialog;

		public class PartDescOrder : IComparer<ConstructionUI.PartDesc>
		{
			public PartDescOrder(GameData data)
			{
				gameData = data;
			}

			public int Compare(ConstructionUI.PartDesc obj1, ConstructionUI.PartDesc obj2)
			{
				int partStarLimit = GetPartStarLimit(obj1.part.Id);
				int partStarLimit2 = GetPartStarLimit(obj2.part.Id);
				if (partStarLimit < partStarLimit2)
				{
					return -1;
				}
				if (partStarLimit > partStarLimit2)
				{
					return 1;
				}
				if (obj1.sortKey < obj2.sortKey)
				{
					return -1;
				}
				if (obj1.sortKey > obj2.sortKey)
				{
					return 1;
				}
				return 0;
			}

			private int GetPartStarLimit(ResourceId partId)
			{
				string currentLevelIdentifier = Singleton<GameManager>.Instance.CurrentLevelIdentifier;
				RaceLevels.LevelUnlockablePartsData levelUnlockableData = gameData.m_raceLevels.GetLevelUnlockableData(currentLevelIdentifier);
				if (levelUnlockableData != null)
				{
					foreach (RaceLevels.UnlockableTier unlockableTier in levelUnlockableData.m_tiers)
					{
						if (LegacyPartIds.ToId(unlockableTier.m_part) == partId)
						{
							return unlockableTier.m_starLimit;
						}
					}
					return -1;
				}
				return -1;
			}

			private GameData gameData;
		}
	}
}
