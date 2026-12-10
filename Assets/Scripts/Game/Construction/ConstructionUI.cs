using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using UnityEngine.Serialization;

namespace RiseAndSwine.Construction
{
	public partial class ConstructionUI : WPFMonoBehaviour
	{
		public List<ConstructionUI.PartDesc> PartDescriptors
		{
			get
			{
				return m_partDescriptors;
			}
		}

		public bool DisableFunctionality
		{
			get
			{
				return m_disableFunctionality;
			}
			set
			{
				m_disableFunctionality = value;
			}
		}

		public List<ConstructionUI.PartDesc> UnlockedParts
		{
			get
			{
				return m_unlockedParts;
			}
		}

		public int RotationCount
		{
			get
			{
				return m_rotationCounter;
			}
		}

		public int MoveCount
		{
			get
			{
				return m_moveCounter;
			}
		}

		private void AddMove()
		{
			m_lastMoveTime = Time.time;
			m_moveCounter++;
		}

		private void OnDestroy()
		{
			EventManager.Disconnect<UIEvent>(new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
			EventManager.Disconnect<CustomizePartUI.PartCustomizationEvent>(new EventManager.OnEvent<CustomizePartUI.PartCustomizationEvent>(OnPartCustomization));
		}

		/// <summary>
		/// <see cref="FindPartDesc(ResourceId)" /> by part type. Since I2-5f of
		/// the resource IDs note only PartRegistryTestSupport calls it, to compare
		/// it with the lookup before I2-4.
		/// </summary>
		public ConstructionUI.PartDesc FindPartDesc(BasePart.PartType partType)
		{
			return FindPartDesc(LegacyPartIds.ToId(partType));
		}

		/// <summary>The first part of the build menu whose part is <paramref name="id" />, or null.</summary>
		public ConstructionUI.PartDesc FindPartDesc(ResourceId id)
		{
			foreach (ConstructionUI.PartDesc partDesc in m_partDescriptors)
			{
				if (partDesc.part.Id == id)
				{
					return partDesc;
				}
			}
			return null;
		}

		public int PartSelectorRowCount()
		{
			return m_partSelector.UsedRows;
		}

		public void SetPartSelectorMaxRowCount(int rows)
		{
			m_partSelector.SetMaxRows(rows);
		}

		public GameObject FindPartButton(ResourceId partId)
		{
			return m_partSelector.FindPartButton(FindPartDesc(partId));
		}

		public void AddUnlockedPart(ResourceId partId, int count)
		{
			foreach (ConstructionUI.PartDesc partDesc in m_partDescriptors)
			{
				if (partDesc.part.Id == partId)
				{
					partDesc.maxCount += count;
					EventManager.Send<PartCountChanged>(new PartCountChanged(partDesc.part.Id, partDesc.CurrentCount));
				}
			}
		}

		private void OnEnable()
		{
			PositionClearAndPlayButtons();
			m_lastMoveTime = Time.time;
			EventManager.Connect<GameTimePaused>(this, new EventManager.OnEvent<GameTimePaused>(ReceiveGameTimePaused));
			KeyListener.keyPressed += HandleKeyPressed;
		}

		private void OnDisable()
		{
			EventManager.Disconnect<GameTimePaused>(new EventManager.OnEvent<GameTimePaused>(ReceiveGameTimePaused));
			KeyListener.keyPressed -= HandleKeyPressed;
		}

		// Q / E flip (rotate) the part under the mouse, the same action as clicking
		// a placed part without dragging it.
		private void HandleKeyPressed(KeyCode key)
		{
			if ((key == KeyCode.Q || key == KeyCode.E) && !Singleton<InputManager>.Instance.UsesTouchInput)
			{
				FlipPartUnderPointer();
			}
		}

		private void FlipPartUnderPointer()
		{
			if (m_disableFunctionality || m_draggedPartIndex != -1 || WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.Building)
			{
				return;
			}
			Vector3 relativePointer = WPFMonoBehaviour.ScreenToZ0(InputManager.MousePosition) - transform.position;
			int gridX = Mathf.RoundToInt(relativePointer.x);
			int gridY = Mathf.RoundToInt(relativePointer.y);
			ResolveLargePartAnchorCell(ref gridX, ref gridY);
			BasePart partUnderPointer = m_contraption.FindPartAt(gridX, gridY);
			if (partUnderPointer == null)
			{
				return;
			}
			if (partUnderPointer.enclosedPart)
			{
				partUnderPointer = partUnderPointer.enclosedPart;
			}
			if (partUnderPointer.m_static)
			{
				return;
			}
			if (m_contraption.Flip(partUnderPointer))
			{
				AddMove();
				m_rotationCounter++;
				Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.rotatePart);
			}
		}

		private void OnApplicationPause(bool paused)
		{
			if (paused && m_draggedPartIndex != -1)
			{
				m_partSelector.ResetSelection();
				if (m_draggedPartIndex != -1)
				{
					SetDraggedPart(-1);
				}
			}
		}

		private void ReceiveGameTimePaused(GameTimePaused data)
		{
			if (data.paused && m_draggedPartIndex != -1)
			{
				m_partSelector.ResetSelection();
				if (m_draggedPartIndex != -1)
				{
					SetDraggedPart(-1);
				}
			}
		}

		private void Awake()
		{
			EventManager.Connect<UIEvent>(this, new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
			EventManager.Connect<CustomizePartUI.PartCustomizationEvent>(this, new EventManager.OnEvent<CustomizePartUI.PartCustomizationEvent>(OnPartCustomization));
			int columnIndex = 0;
			int rowIndex = 0;
			int acceptedPartCount = 0;
			foreach (GameObject partPrefab in WPFMonoBehaviour.gameData.m_parts)
			{
				Transform partTransform = partPrefab.transform;
				m_partPrefabs.Add(partTransform);
				BasePart basePart = partPrefab.GetComponent<BasePart>();
				int partTypeCount = WPFMonoBehaviour.levelManager.GetPartTypeCount(basePart.Id);
				if (partTypeCount != 0 || m_purchasableParts.Contains(partTransform))
				{
					Transform partInstance = Instantiate<Transform>(partTransform);
					basePart = partInstance.GetComponent<BasePart>();
					partInstance.gameObject.SetActive(false);
					partInstance.parent = base.transform;
					MeshRenderer iconRenderer = partInstance.GetComponent<MeshRenderer>();
					if (basePart.m_constructionIconSprite)
					{
						iconRenderer = basePart.m_constructionIconSprite.GetComponent<MeshRenderer>();
					}
					if (iconRenderer)
					{
						if (iconRenderer.sharedMaterial)
						{
							Texture mainTexture = iconRenderer.sharedMaterial.mainTexture;
							if (mainTexture)
							{
								ConstructionUI.PartDesc partDesc = new ConstructionUI.PartDesc();
								partDesc.part = basePart;
								partDesc.tex = mainTexture;
								partDesc.coordX = columnIndex;
								partDesc.coordY = rowIndex;
								partDesc.useCount = 0;
								partDesc.maxCount = partTypeCount;
								partDesc.customPartIndex = 0;
								if (WPFMonoBehaviour.levelManager.IsSandbox && !(WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode))
								{
									int unlockedSandboxPartCount = GameProgress.GetUnlockedSandboxPartCount(basePart.Id);
									if (unlockedSandboxPartCount > 0)
									{
										GameProgress.SetUnlockedSandboxPartCount(basePart.Id, 0);
										ConstructionUI.PartDesc sandboxPartDesc = new ConstructionUI.PartDesc();
										sandboxPartDesc.part = partDesc.part;
										sandboxPartDesc.maxCount = unlockedSandboxPartCount;
										sandboxPartDesc.customPartIndex = 0;
										m_unlockedParts.Add(sandboxPartDesc);
										partDesc.maxCount -= unlockedSandboxPartCount;
									}
									unlockedSandboxPartCount = GameProgress.GetUnlockedSandboxPartCount(Singleton<GameManager>.Instance.CurrentSceneName, basePart.Id);
									if (unlockedSandboxPartCount > 0)
									{
										GameProgress.SetUnlockedSandboxPartCount(Singleton<GameManager>.Instance.CurrentSceneName, basePart.Id, 0);
										ConstructionUI.PartDesc scenePartDesc = new ConstructionUI.PartDesc();
										scenePartDesc.part = partDesc.part;
										scenePartDesc.maxCount = unlockedSandboxPartCount;
										scenePartDesc.customPartIndex = 0;
										m_unlockedParts.Add(scenePartDesc);
										partDesc.maxCount -= unlockedSandboxPartCount;
									}
								}
								m_partDescriptors.Add(partDesc);
								WPFMonoBehaviour.levelManager.TotalAvailableParts += partTypeCount;
								columnIndex++;
								if (columnIndex >= m_partsPerRow)
								{
									columnIndex = 0;
									rowIndex++;
								}
								acceptedPartCount++;
							}
						}
					}
				}
			}
			if (WPFMonoBehaviour.levelManager)
			{
				m_contraption = WPFMonoBehaviour.levelManager.ContraptionProto;
			}
			if (!m_contraption)
			{
				m_contraption = new GameObject("Contraption")
				{
					transform =
					{
						parent = transform,
						localPosition = Vector3.zero
					}
				}.AddComponent<Contraption>();
			}
			m_gridCellPrefab = ((!WPFMonoBehaviour.levelManager.GridCellPrefab) ? m_gridCellPrefab : WPFMonoBehaviour.levelManager.GridCellPrefab.transform);
			if (m_gridCellPrefab)
			{
				GameObject gridRoot = new GameObject();
				gridRoot.transform.parent = transform;
				gridRoot.transform.localPosition = Vector3.zero;
				for (int gridRow = 0; gridRow < WPFMonoBehaviour.levelManager.GridHeight; gridRow++)
				{
					for (int gridColumn = WPFMonoBehaviour.levelManager.GridXMin; gridColumn <= WPFMonoBehaviour.levelManager.GridXMax; gridColumn++)
					{
						if (WPFMonoBehaviour.levelManager.CanPlacePartAtGridCell(gridColumn, gridRow))
						{
							Transform cell = Instantiate<Transform>(m_gridCellPrefab);
							cell.transform.parent = gridRoot.transform;
							cell.localPosition = new Vector3((float)gridColumn, (float)gridRow, 1f);
							int cellKey = gridRow * 1000 + gridColumn;
							m_gridCellsByKey[cellKey] = cell;
						}
					}
				}
				m_grid = gridRoot.transform;
			}
			GameObject ingameGui = GameObject.Find("InGameGUI");
			if (ingameGui)
			{
				clearButton = ingameGui.transform.Find("InGameBuildMenu").Find("ClearButton").gameObject;
				playButton = ingameGui.transform.Find("InGameBuildMenu").Find("PlayButton").gameObject;
				moveButtons = ingameGui.transform.Find("InGameBuildMenu").Find("MoveButtons").gameObject;
				moveLeftButton = moveButtons.transform.Find("MoveLeftButton").gameObject;
				moveRightButton = moveButtons.transform.Find("MoveRightButton").gameObject;
				moveUpButton = moveButtons.transform.Find("MoveUpButton").gameObject;
				moveDownButton = moveButtons.transform.Find("MoveDownButton").gameObject;
				m_partSelector = ingameGui.transform.Find("InGameBuildMenu").Find("PartSelector").GetComponent<PartSelector>();
				m_partSelector.SetParts(m_partDescriptors);
			}
		}

		public void SetCurrentContraption()
		{
			m_contraption = WPFMonoBehaviour.levelManager.ContraptionProto;
		}

		private void Update()
		{
			m_useDragOffset = (Singleton<InputManager>.Instance.UsesTouchInput && !Singleton<BuildCustomizationLoader>.Instance.IsHDVersion);
			m_allowDragPlacement = !Singleton<InputManager>.Instance.UsesTouchInput;

			if (m_disableFunctionality)
			{
				return;
			}
			if (m_draggedPartIndex != -1)
			{
				m_lastMoveTime = Time.time;
				if (m_dragIcon)
				{
					Vector3 pointerWorld = WPFMonoBehaviour.hudCamera.GetComponent<Camera>().ScreenToWorldPoint(GuiManager.GetPointer().position);
					pointerWorld.z = WPFMonoBehaviour.hudCamera.transform.position.z + 2f;
					pointerWorld += m_dragOffset;
					pointerWorld += m_dragIconOffset;
					m_dragIcon.transform.position = pointerWorld;
				}
			}
			PositionClearAndPlayButtons();
			if (Touch.activeTouches.Count > 1)
			{
				CancelDrag();
			}
			HandleDragging();
		}

		private void PositionClearAndPlayButtons()
		{
			SetHudPositionFromRelativeLevelPosition(clearButton, new Vector3((float)WPFMonoBehaviour.levelManager.GridXMin - 1f, 0.5f * (float)(WPFMonoBehaviour.levelManager.GridHeight - 1), 0f), new Vector3(-1.2f, 0f, 0f));
			SetHudPositionFromRelativeLevelPosition(playButton, new Vector3((float)WPFMonoBehaviour.levelManager.GridXMax + 1f, 0.5f * (float)(WPFMonoBehaviour.levelManager.GridHeight - 1), 0f), new Vector3(1.2f, 0f, 0f));
		}

		public void CheckUnlockedParts()
		{
			List<ConstructionUI.PartDesc> sandboxUnlockedParts = new List<ConstructionUI.PartDesc>();
			List<ConstructionUI.PartDesc> unlockedPartDescs = new List<ConstructionUI.PartDesc>();
			int columnIndex = 0;
			int rowIndex = 0;
			int acceptedPartCount = 0;
			int unlockedCount = 0;
			foreach (Transform partPrefab in m_partPrefabs)
			{
				Transform partInstance = Instantiate<Transform>(partPrefab);
				BasePart basePart = partInstance.GetComponent<BasePart>();
				partInstance.gameObject.SetActive(false);
				int partTypeCount = WPFMonoBehaviour.levelManager.GetPartTypeCount(basePart.Id);
				if (partTypeCount == 0 && !m_purchasableParts.Contains(partPrefab))
				{
					Destroy(partInstance.gameObject);
				}
				else
				{
					partInstance.parent = base.transform;
					MeshRenderer iconRenderer = partInstance.GetComponent<MeshRenderer>();
					if (partInstance.GetComponent<BasePart>().m_constructionIconSprite)
					{
						iconRenderer = partInstance.GetComponent<BasePart>().m_constructionIconSprite.GetComponent<MeshRenderer>();
					}
					if (iconRenderer)
					{
						if (iconRenderer.sharedMaterial)
						{
							Texture mainTexture = iconRenderer.sharedMaterial.mainTexture;
							if (mainTexture)
							{
								ConstructionUI.PartDesc partDesc = new ConstructionUI.PartDesc();
								partDesc.part = basePart;
								partDesc.tex = mainTexture;
								partDesc.coordX = columnIndex;
								partDesc.coordY = rowIndex;
								partDesc.useCount = WPFMonoBehaviour.levelManager.ContraptionProto.GetPartCount(basePart.Id);
								partDesc.maxCount = partTypeCount;
								partDesc.customPartIndex = 0;
								if (WPFMonoBehaviour.levelManager.IsSandbox)
								{
									int unlockedSandboxPartCount = GameProgress.GetUnlockedSandboxPartCount(basePart.Id);
									if (unlockedSandboxPartCount > 0)
									{
										GameProgress.SetUnlockedSandboxPartCount(basePart.Id, 0);
										sandboxUnlockedParts.Add(new ConstructionUI.PartDesc
										{
											part = partDesc.part,
											maxCount = unlockedSandboxPartCount,
											customPartIndex = 0
										});
										partDesc.maxCount -= unlockedSandboxPartCount;
									}
									if (unlockedSandboxPartCount > 0)
									{
										unlockedCount += unlockedSandboxPartCount;
										WPFMonoBehaviour.levelManager.TotalAvailableParts += unlockedSandboxPartCount;
									}
									unlockedSandboxPartCount = GameProgress.GetUnlockedSandboxPartCount(Singleton<GameManager>.Instance.CurrentSceneName, basePart.Id);
									if (unlockedSandboxPartCount > 0)
									{
										GameProgress.SetUnlockedSandboxPartCount(Singleton<GameManager>.Instance.CurrentSceneName, basePart.Id, 0);
										sandboxUnlockedParts.Add(new ConstructionUI.PartDesc
										{
											part = partDesc.part,
											maxCount = unlockedSandboxPartCount,
											customPartIndex = 0
										});
										partDesc.maxCount -= unlockedSandboxPartCount;
									}
									if (unlockedSandboxPartCount > 0)
									{
										unlockedCount += unlockedSandboxPartCount;
										WPFMonoBehaviour.levelManager.TotalAvailableParts += unlockedSandboxPartCount;
									}
									columnIndex++;
									if (columnIndex >= m_partsPerRow)
									{
										columnIndex = 0;
										rowIndex++;
									}
									acceptedPartCount++;
								}
								unlockedPartDescs.Add(partDesc);
							}
						}
					}
				}
			}
			m_unlockedParts = sandboxUnlockedParts;
			if (unlockedCount > 0)
			{
				m_partDescriptors = unlockedPartDescs;
				RefreshButtons();
			}
			if (OnPartsUnlocked != null)
			{
				OnPartsUnlocked();
			}
		}

		public void RefreshButtons()
		{
			m_partSelector.SetParts(m_partDescriptors);
		}

		private void HandlePreviewSwipe()
		{
			if (m_draggedPartIndex == -1)
			{
				GuiManager.Pointer pointer = GuiManager.GetPointer();
				if (pointer.down)
				{
					m_previewSwipeStarted = true;
					m_previewSwipeStartPosition = pointer.position;
				}
				if (pointer.up)
				{
					if (m_previewSwipeStarted)
					{
						float swipeDistance = Vector3.Distance(m_previewSwipeStartPosition, pointer.position);
						swipeDistance /= (float)Screen.width;
						if (swipeDistance > 0.4f)
						{
							EventManager.Send<UIEvent>(new UIEvent(UIEvent.Type.Preview));
						}
					}
					m_previewSwipeStarted = false;
				}
			}
			else
			{
				m_previewSwipeStarted = false;
			}
		}

		private void HandleTutorialButton()
		{
			if (!m_tutorialPulseDone)
			{
				int tutorialBookOpenCount = GameProgress.GetTutorialBookOpenCount();
				if (tutorialBookOpenCount < 3)
				{
					if (Time.time - m_lastMoveTime > 7.5f * (float)tutorialBookOpenCount)
					{
						EventManager.Send<PulseButtonEvent>(new PulseButtonEvent(UIEvent.Type.OpenTutorial, true));
						m_tutorialPulseDone = true;
					}
				}
				else
				{
					m_tutorialPulseDone = true;
				}
			}
		}

		public Vector3 RelativeLevelPositionToHudPosition(Vector3 levelOffset)
		{
			Vector3 levelPosition = transform.position + levelOffset;
			Vector3 screenPosition = Camera.main.WorldToScreenPoint(levelPosition);
			return WPFMonoBehaviour.hudCamera.GetComponent<Camera>().ScreenToWorldPoint(screenPosition);
		}

		private void SetHudPositionFromRelativeLevelPosition(GameObject obj, Vector3 levelOffset, Vector3 hudOffset)
		{
			Vector3 currentPosition = obj.transform.position;
			float currentZ = currentPosition.z;
			Vector3 levelPosition = transform.position + levelOffset;
			Vector3 screenPosition = Camera.main.WorldToScreenPoint(levelPosition);
			Vector3 hudPosition = WPFMonoBehaviour.hudCamera.GetComponent<Camera>().ScreenToWorldPoint(screenPosition);
			hudPosition += hudOffset;
			hudPosition.z = currentZ;
			if (Vector3.SqrMagnitude(currentPosition - hudPosition) > 1E-06f)
			{
				obj.transform.position = hudPosition;
			}
		}

		private void ReceiveUIEvent(UIEvent data)
		{
			switch (data.type)
			{
				case UIEvent.Type.MoveContraptionLeft:
					MoveContraption(-1, 0);
					break;
				case UIEvent.Type.MoveContraptionRight:
					MoveContraption(1, 0);
					break;
				case UIEvent.Type.MoveContraptionUp:
					MoveContraption(0, 1);
					break;
				case UIEvent.Type.MoveContraptionDown:
					MoveContraption(0, -1);
					break;
			}
		}

		public static void SetSortingOrder(GameObject target, int sortingOrder, string sortingLayer = "")
		{
			if (target == null)
			{
				return;
			}
			Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
			if (renderers == null || renderers.Length == 0)
			{
				return;
			}
			for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
			{
				if (!string.IsNullOrEmpty(sortingLayer))
				{
					renderers[rendererIndex].sortingLayerName = sortingLayer;
				}
				renderers[rendererIndex].sortingOrder = sortingOrder;
			}
		}

		public void SetEnabled(bool enableUI, bool enableGrid)
		{
			if (m_grid)
			{
				m_grid.gameObject.SetActive(enableGrid);
			}
			m_partSelector.SetConstructionUI(this);
			if (enableUI)
			{
				m_contraption.RefreshConnections();
			}
			gameObject.SetActive(enableUI || enableGrid);
			enabled = enableUI;
		}

		public void ApplySuperGlue(bool apply)
		{
			m_contraption.ApplySuperGlue(Glue.Type.Regular);
		}

		public void ApplySuperMagnet(bool apply)
		{
			m_contraption.HasSuperMagnet = apply;
		}

		public void ApplyTurboCharge(bool apply)
		{
			m_contraption.HasTurboCharge = apply;
		}

		public void ApplyNightVision(bool apply)
		{
			m_contraption.HasNightVision = apply;
		}

		public void PlayPartPlacedSound()
		{
			if (Singleton<AudioManager>.IsInstantiated())
			{
				Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.placePart);
			}
		}

		public void PlayDragSound()
		{
			if (WPFMonoBehaviour.gameData.commonAudioCollection.dragPart != null && Singleton<AudioManager>.IsInstantiated())
			{
				Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.dragPart);
			}
		}

		public void PlayRemoveSound()
		{
			if (Singleton<AudioManager>.IsInstantiated())
			{
				Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.removePart);
			}
		}

		public Action OnPartsUnlocked;

		public List<Transform> m_purchasableParts = new List<Transform>();

		public Transform m_gridPrefab;

		[FormerlySerializedAs("m_cellPrefab")]
		public Transform m_gridCellPrefab;

		[FormerlySerializedAs("m_itemsPerRow")]
		public int m_partsPerRow = 14;

		public float m_offsetX = 0.2f;

		public float m_offsetY = 0.2f;

		public float m_spacingX = 0.06f;

		public float m_scale = 0.1f;

		public Texture2D m_cellTextureValid;

		public Texture2D m_cellTextureInvalid;

		public Texture2D m_textureSelected;

		protected Transform m_grid;

		protected Dictionary<int, Transform> m_gridCellsByKey = new Dictionary<int, Transform>();

		protected List<Transform> m_partInstances = new List<Transform>();

		protected List<ConstructionUI.PartDesc> m_partDescriptors = new List<ConstructionUI.PartDesc>();

		protected List<ConstructionUI.PartDesc> m_purchasablePartDescs = new List<ConstructionUI.PartDesc>();

		protected List<ConstructionUI.PartDesc> m_unlockedParts = new List<ConstructionUI.PartDesc>();

		protected Contraption m_contraption;

		protected int m_draggedPartIndex = -1;

		protected int m_draggedPartCustomizationIndex;

		protected bool m_draggingFromContraption;

		private bool m_dragStartedFromContraption;

		protected int m_draggedPartOriginX;

		protected int m_draggedPartOriginY;

		private int m_dragStartedX;

		private int m_dragStartedY;

		protected int m_flipCount;

		protected int m_selectedPartIndex = -1;

		protected BasePart.GridRotation m_draggedPartRotation;

		protected bool m_draggedPartFlipped;

		protected GUIStyle m_textStyle;

		private GameObject clearButton;

		private GameObject playButton;

		private GameObject moveButtons;

		private GameObject moveLeftButton;

		private GameObject moveRightButton;

		private GameObject moveUpButton;

		private GameObject moveDownButton;

		private List<Transform> m_partPrefabs = new List<Transform>();

		private PartSelector m_partSelector;

		private GameObject m_dragIcon;

		private bool m_useDragOffset = true;

		private Vector3 m_dragOffset;

		private Vector3 m_dragIconOffset = Vector3.zero;

		private Transform m_highlightedGridCell;

		private bool m_dragStarted;

		private Vector3 m_dragStartPosition;

		private Vector3 m_rightDragStartPosition;

		private bool m_modifierDeleteActive;

		private int m_moveCounter;

		private int m_rotationCounter;

		private float m_lastMoveTime;

		private bool m_tutorialPulseDone;

		private bool m_previewSwipeStarted;

		private Vector3 m_previewSwipeStartPosition;

		private bool m_allowDragPlacement;

		private bool m_disableFunctionality;

		private ResourceId m_currentCustomizablePartId;

		public class PartDesc
		{
			public int CurrentCount
			{
				get
				{
					return maxCount - useCount;
				}
			}

			public BasePart part;

			public Texture tex;

			public int coordX;

			public int coordY;

			public int useCount;

			public int maxCount;

			public int sortKey;

			public int customPartIndex;

			public Transform currentPartIcon;
		}
	}
}
