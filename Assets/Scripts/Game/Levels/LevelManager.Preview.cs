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
		private void UpdatePreview()
		{
			m_previewTime += Time.deltaTime * m_previewSpeed;
			bool inputPressed = Touch.activeTouches.Count > 0 || Mouse.current?.leftButton.wasPressedThisFrame == true;
			if (m_previewTime > m_previewWaitTime || inputPressed)
			{
				SetGameState(LevelManager.GameState.PreviewMoving);
			}
		}

		private void UpdatePreviewMoving()
		{
			m_previewTime += Time.deltaTime * m_previewSpeed;
		}

		private void UpdateRunning()
		{
			const float timerStartDistanceFromSpawn = 1f;
			if (m_timeStarted)
			{
				TimeElapsed += Time.deltaTime;
			}
			else if (Vector3.Distance(ContraptionRunning.FindPig().transform.position, PigStartPosition) >= timerStartDistanceFromSpawn)
			{
				m_timeStarted = true;
			}
		}

		private void UpdateShowUnlockedParts()
		{
			if (!m_unlockedPartBackground)
			{
				m_unlockedPartBackground = new GameObject();
				m_unlockedPartBackground.transform.position = new Vector3(WPFMonoBehaviour.hudCamera.transform.position.x, WPFMonoBehaviour.hudCamera.transform.position.y, WPFMonoBehaviour.hudCamera.transform.position.z + 2f);
				float backgroundScale = WPFMonoBehaviour.hudCamera.orthographicSize * 0.15f;
				m_unlockedPartBackground.transform.localScale = new Vector3(backgroundScale, backgroundScale, backgroundScale);
				GameObject background = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_partAppearBackground);
				background.transform.parent = m_unlockedPartBackground.transform;
				background.transform.localPosition = Vector3.zero;
				background.transform.localScale = Vector3.one;
				background.GetComponent<AnimationPlayback>().Play("BringInPartBox");
			}
			m_partShowTimer += Time.deltaTime;
			if (m_unlockedPartIndex == -1)
			{
				if (m_partShowTimer > 0.6f)
				{
					m_partShowTimer = 0f;
					m_unlockedPartIndex = 0;
				}
				return;
			}
			if (m_partShowTimer < 1.25f && m_unlockedPartIndex < m_unlockedParts.Count)
			{
				ConstructionUI.PartDesc partDesc = m_unlockedParts[m_unlockedPartIndex];
				if (!m_dragIcon)
				{
					m_dragIcon = new GameObject();
					float iconScale = Vector3.Distance(m_constructionUI.GridPositionToGuiPosition(0, 0), m_constructionUI.GridPositionToGuiPosition(1, 0));
					m_dragIcon.transform.localScale = new Vector3(iconScale, iconScale, iconScale);
					m_dragIcon.transform.position = new Vector3(WPFMonoBehaviour.hudCamera.transform.position.x, WPFMonoBehaviour.hudCamera.transform.position.y, WPFMonoBehaviour.hudCamera.transform.position.z + 1f);
					GameObject icon = Instantiate<GameObject>(partDesc.part.m_constructionIconSprite.gameObject, new Vector3(1000f, 0f, 0f), Quaternion.identity);
					icon.transform.parent = m_dragIcon.transform;
					icon.transform.localScale = Vector3.one;
					icon.transform.localPosition = Vector3.zero;
					icon.AddComponent<AnimationPlayback>();
					icon.GetComponent<AnimationPlayback>().AddClip(WPFMonoBehaviour.gameData.m_partAppearAnimation, "PartAppear");
					icon.GetComponent<AnimationPlayback>().Play("PartAppear");
				}
				if (m_partShowTimer > 0.75f)
				{
					Vector3 iconStart = new Vector3(WPFMonoBehaviour.hudCamera.transform.position.x, WPFMonoBehaviour.hudCamera.transform.position.y, WPFMonoBehaviour.hudCamera.transform.position.z + 1f);
					GameObject partButton = m_constructionUI.FindPartButton(partDesc.part.Id);
					if (partButton == null)
					{
						return;
					}
					Vector3 partButtonPosition = partButton.transform.position;
					partButtonPosition.z = WPFMonoBehaviour.hudCamera.transform.position.z + 1f;
					partButtonPosition.z = WPFMonoBehaviour.hudCamera.transform.position.z + 1f;
					List<Vector3> spline = new List<Vector3>();
					spline.Add(iconStart);
					spline.Add(iconStart);
					spline.Add(new Vector3(0.4f * iconStart.x + 0.6f * partButtonPosition.x, 0.2f * iconStart.y + 0.8f * partButtonPosition.y, iconStart.z));
					spline.Add(partButtonPosition);
					float curveT = MathsUtil.EaseInOutQuad(m_partShowTimer - 0.75f, 0f, 1f, 0.5f);
					m_dragIcon.transform.position = Tutorial.PositionOnSpline(spline, curveT);
				}
			}
			else
			{
				if (m_unlockedPartIndex < m_unlockedParts.Count)
				{
					ConstructionUI.PartDesc partDesc2 = m_unlockedParts[m_unlockedPartIndex];
					m_constructionUI.AddUnlockedPart(partDesc2.part.Id, partDesc2.maxCount);
				}
				m_partShowTimer = 0f;
				m_unlockedPartIndex++;
				Destroy(m_dragIcon);
				m_dragIcon = null;
				if (m_unlockedPartIndex >= m_unlockedParts.Count)
				{
					m_unlockedPartBackground.transform.GetChild(0).GetComponent<AnimationPlayback>().Play("BringOutPartBox");
					Destroy(m_unlockedPartBackground, 1f);
					m_unlockedPartBackground = null;
					SetGameState(LevelManager.GameState.Building);
				}
			}
		}
	}
}
