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
		public void PlaceBuildArea()
		{
			const float groundProbeDistance = 100f;
			const float buildAreaGroundClearance = 1.1f;
			const float gridCellClearanceProbeRadius = 0.55f;
			float pigLocalX = m_gameMode.ContraptionProto.FindPig().transform.localPosition.x;
			Vector3 pigPosition = m_gameMode.ContraptionRunning.FindPig().transform.position;
			Vector3 buildPosition = pigPosition;
			int layerMask = 1 << LayerMask.NameToLayer("Ground");
			RaycastHit groundHit;
			if (GamePhysics.Raycast(new Ray(pigPosition, new Vector3(0f, -1f, 0f)), out groundHit, groundProbeDistance, layerMask))
			{
				buildPosition.y = pigPosition.y - groundHit.distance + buildAreaGroundClearance;
			}
			buildPosition.x = pigPosition.x - pigLocalX;
			int bestColumnScore = 0;
			int bestColumn = 0;
			for (int column = GridXMin; column <= GridXMax; column++)
			{
				int columnScore = 0;
				for (int row = 0; row < GridHeight; row++)
				{
					for (int checkColumn = GridXMin - 1; checkColumn <= GridXMax + 1; checkColumn++)
					{
						bool freeCell = !GamePhysics.CheckSphere(buildPosition + new Vector3((float)(checkColumn + column), (float)row, 0f), gridCellClearanceProbeRadius, layerMask);
						if (freeCell)
						{
							columnScore++;
						}
					}
				}
				int score = columnScore;
				if (column == 0)
				{
					score++;
				}
				if (score > bestColumnScore)
				{
					bestColumnScore = score;
					bestColumn = column;
				}
			}
			buildPosition.x += (float)bestColumn;
			buildPosition.z = 0f;
			m_constructionUI.transform.position = buildPosition;
			m_gameMode.ContraptionProto.transform.position = buildPosition;
		}

		public void CreateGrid(int newGridWidth, int newGridHeight, int newGridXMin, int newGridXMax, Vector3 position)
		{
			m_gridWidth = newGridWidth;
			m_gridHeight = newGridHeight;
			m_gridXmin = newGridXMin;
			m_gridXmax = newGridXMax;
			m_levelStart = position;
			if (WPFMonoBehaviour.gameData.m_constructionUIPrefab)
			{
				Transform constructionUI = Instantiate<Transform>(WPFMonoBehaviour.gameData.m_constructionUIPrefab);
				constructionUI.gameObject.name = WPFMonoBehaviour.gameData.m_constructionUIPrefab.name;
				if (constructionUI)
				{
					m_constructionUI = constructionUI.GetComponent<ConstructionUI>();
					constructionUI.position = position;
				}
			}
		}

		public bool CanPlacePartAtGridCell(int x, int y)
		{
			if (x < m_gridXmin || x > m_gridXmax || y < 0 || y >= m_gridHeight)
			{
				return false;
			}
			int rowIndex = m_gridHeight - y - 1;
			int column = x - m_gridXmin;
			int rowMask = CurrentConstructionGridRows[rowIndex];
			return (rowMask & 1 << column) != 0;
		}

		public BasePart BuildPart(ContraptionDataset.ContraptionDatasetUnit cdu, BasePart partPrefab)
		{
			BasePart placedPart = WPFMonoBehaviour.levelManager.ConstructionUI.SetPartAt(cdu.x, cdu.y, partPrefab, false);
			if (cdu.flipped)
			{
				placedPart.SetFlipped(true);
			}
			else
			{
				placedPart.SetRotation((BasePart.GridRotation)cdu.rot);
			}
			return placedPart;
		}

		public int GetPartTypeCount(ResourceId partId)
		{
			if (UnityEngine.Application.isPlaying)
			{
				return m_gameMode.GetPartCount(partId);
			}
			int count = 0;
			foreach (PartCount partCountEntry in m_partTypeCounts)
			{
				if (partCountEntry.Id == partId)
				{
					count += partCountEntry.Count;
					break;
				}
			}
			if (m_useSecondStarParts)
			{
				foreach (PartCount extraPartCount in m_extraPartsForSecondStar)
				{
					if (extraPartCount.Id == partId)
					{
						count += extraPartCount.Count;
						break;
					}
				}
			}
			if (m_sandbox && !(CurrentGameMode is CakeRaceMode))
			{
				if (!m_collectPartBoxesSandbox)
				{
					count += GameProgress.GetSandboxPartCount(partId);
				}
				count += GameProgress.GetSandboxPartCount(Singleton<GameManager>.Instance.CurrentSceneName, partId);
			}
			return count;
		}
	}
}
