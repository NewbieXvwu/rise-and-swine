using System;
using System.Collections;
using RiseAndSwine.Modding;
using RiseAndSwine.Replay;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Cameras;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Messages;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using UnityEngine.Serialization;

namespace RiseAndSwine.Levels
{
	public sealed partial class LevelManager
	{
		public void StartAutoBuild(TextAsset contraptionQuality)
		{
			Singleton<GuiManager>.Instance.IsEnabled = false;
			ConstructionUI.ClearContraption();
			m_autoBuildData = WPFPrefs.LoadContraptionDataset(contraptionQuality);
			SetAutoBuildOrder(m_autoBuildData);
			m_autoBuildTimer = 0f;
			m_mechanicDustTimer = 0f;
			m_autoBuildIndex = 0;
			m_autoBuildPhase = 0;
			m_inGameGui.BuildMenu.PigMechanic.SetTime(0.6f);
			m_inGameGui.BuildMenu.PigMechanic.Play();
		}

		private void UpdateAutoBuild()
		{
			const float mechanicOffscreenOffset = 2.5f;
			const float mechanicTravelSeconds = 0.7f;
			const float mechanicDustIntervalSeconds = 0.125f;
			const float mechanicArrivalPhaseSeconds = 1f;
			const float partPlacementSeconds = 0.2f;
			m_autoBuildTimer += Time.deltaTime;
			if (m_autoBuildPhase == 0)
			{
				Vector3 gridCorner = m_constructionUI.RelativeLevelPositionToHudPosition(new Vector3((float)WPFMonoBehaviour.levelManager.GridXMax + 0.5f, -0.5f, 0f));
				Vector3 offscreenStart = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)Screen.width, 0f, 0f));
				offscreenStart.x += mechanicOffscreenOffset;
				offscreenStart.y = gridCorner.y;
				offscreenStart.z = gridCorner.z;
				if (m_autoBuildTimer <= ((!m_fastBuilding) ? mechanicTravelSeconds : m_mechanicAnimationTimerOverride))
				{
					float curveT = MathsUtil.EaseInOutQuad(m_autoBuildTimer, 0f, 1f, (!m_fastBuilding) ? mechanicTravelSeconds : m_mechanicAnimationTimerOverride);
					GameObject mechanic = GameObject.Find("PigMechanic");
					mechanic.transform.position = Vector3.Slerp(offscreenStart, gridCorner, curveT);
					m_mechanicDustTimer += Time.deltaTime;
					if (m_mechanicDustTimer > mechanicDustIntervalSeconds)
					{
						m_mechanicDustTimer = 0f;
						Vector3 mechanicScreen = WPFMonoBehaviour.hudCamera.WorldToScreenPoint(mechanic.transform.position + Vector3.down);
						Vector3 mechanicWorld = Camera.main.ScreenToWorldPoint(mechanicScreen);
						WPFMonoBehaviour.effectManager.CreateParticles(WPFMonoBehaviour.gameData.m_dustParticles, mechanicWorld, false);
					}
				}
				else if (m_autoBuildTimer > ((!m_fastBuilding) ? mechanicArrivalPhaseSeconds : m_mechanicAnimationTimerOverride))
				{
					m_autoBuildPhase = 1;
				}
			}
			else if (m_autoBuildPhase == 1)
			{
				if (m_autoBuildPart == null)
				{
					if (m_autoBuildTimer > ((!m_fastBuilding) ? partPlacementSeconds : m_animationTimerOverride))
					{
						m_autoBuildTimer = 0f;
						if (m_autoBuildIndex < m_autoBuildData.ContraptionDatasetList.Count)
						{
							ContraptionDataset.ContraptionDatasetUnit datasetUnit = m_autoBuildData.ContraptionDatasetList[m_autoBuildIndex];
							ConstructionUI.PartDesc partDesc = m_constructionUI.FindPartDesc(LegacyPartIds.ToId(datasetUnit.partType));
							if (partDesc != null)
							{
								partDesc.useCount++;
								EventManager.Send(new PartCountChanged(partDesc.part.Id, partDesc.CurrentCount));
							}
							m_autoBuildPart = partDesc;
							m_dragIcon = Instantiate<GameObject>(partDesc.part.m_constructionIconSprite.gameObject, new Vector3(1000f, 0f, 0f), Quaternion.identity);
							float iconScale = Vector3.Distance(m_constructionUI.GridPositionToGuiPosition(0, 0), m_constructionUI.GridPositionToGuiPosition(1, 0));
							m_dragIcon.transform.localScale = new Vector3(iconScale, iconScale, iconScale);
						}
						else
						{
							m_autoBuildPhase = 2;
						}
					}
				}
				else if (m_autoBuildTimer < ((!m_fastBuilding) ? partPlacementSeconds : m_animationTimerOverride))
				{
					ContraptionDataset.ContraptionDatasetUnit datasetUnit = m_autoBuildData.ContraptionDatasetList[m_autoBuildIndex];
					GameObject partButton = GameObject.Find("PartSelector").GetComponent<PartSelector>().FindPartButton(m_autoBuildPart);
					Vector3 partButtonPosition = partButton.transform.position;
					partButtonPosition.z = WPFMonoBehaviour.hudCamera.transform.position.z + 1f;
					Vector3 partIconPosition = m_constructionUI.RelativeLevelPositionToHudPosition(new Vector3((float)datasetUnit.x, (float)datasetUnit.y, 0f));
					partIconPosition.z = WPFMonoBehaviour.hudCamera.transform.position.z + 1f;
					List<Vector3> spline = new List<Vector3>();
					spline.Add(partButtonPosition);
					spline.Add(new Vector3(0.4f * partButtonPosition.x + 0.6f * partIconPosition.x, 0.2f * partButtonPosition.y + 0.8f * partIconPosition.y, partButtonPosition.z));
					spline.Add(partIconPosition);
					float curveT = MathsUtil.EaseInOutQuad(m_autoBuildTimer, 0f, 1f, partPlacementSeconds);
					m_dragIcon.transform.position = Tutorial.PositionOnSpline(spline, curveT);
				}
				else if (m_autoBuildTimer > ((!m_fastBuilding) ? partPlacementSeconds : m_animationTimerOverride))
				{
					Destroy(m_dragIcon);
					ContraptionDataset.ContraptionDatasetUnit datasetUnit = m_autoBuildData.ContraptionDatasetList[m_autoBuildIndex];
					BasePart placedPart = BuildPart(datasetUnit, m_autoBuildPart.part);
					placedPart.GetComponent<BasePart>().ChangeVisualConnections();
					ContraptionProto.RefreshNeighbours(placedPart.m_coordX, placedPart.m_coordY);
					Vector3 worldPosition = m_constructionUI.GridPositionToWorldPosition(datasetUnit.x, datasetUnit.y);
					worldPosition.z += -1f;
					WPFMonoBehaviour.effectManager.CreateParticles(WPFMonoBehaviour.gameData.m_constructionParticles, worldPosition, false);
					m_autoBuildIndex++;
					m_autoBuildPart = null;
					m_autoBuildTimer = 0f;
				}
			}
			else if (m_autoBuildPhase == 2)
			{
				Vector3 gridCorner = m_constructionUI.RelativeLevelPositionToHudPosition(new Vector3((float)WPFMonoBehaviour.levelManager.GridXMax + 0.5f, -0.5f, 0f));
				Vector3 offscreenStart = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)Screen.width, 0f, 0f));
				offscreenStart.x += mechanicOffscreenOffset;
				offscreenStart.y = gridCorner.y;
				offscreenStart.z = gridCorner.z;
				if (m_autoBuildTimer <= ((!m_fastBuilding) ? mechanicTravelSeconds : m_mechanicAnimationTimerOverride))
				{
					float curveT = MathsUtil.EaseInOutQuad(m_autoBuildTimer, 0f, 1f, (!m_fastBuilding) ? mechanicTravelSeconds : m_mechanicAnimationTimerOverride);
					GameObject mechanic = GameObject.Find("PigMechanic");
					mechanic.transform.position = Vector3.Slerp(gridCorner, offscreenStart, curveT);
					m_mechanicDustTimer += Time.deltaTime;
					if (m_mechanicDustTimer > mechanicDustIntervalSeconds)
					{
						m_mechanicDustTimer = 0f;
						Vector3 mechanicScreen = WPFMonoBehaviour.hudCamera.WorldToScreenPoint(mechanic.transform.position + Vector3.down);
						Vector3 mechanicWorld = Camera.main.ScreenToWorldPoint(mechanicScreen);
						WPFMonoBehaviour.effectManager.CreateParticles(WPFMonoBehaviour.gameData.m_dustParticles, mechanicWorld, false);
					}
				}
				else
				{
					SetGameState(LevelManager.GameState.Building);
					m_constructionUI.SetMoveButtonStates();
					Singleton<GuiManager>.Instance.IsEnabled = true;
				}
			}
		}
	}
}
