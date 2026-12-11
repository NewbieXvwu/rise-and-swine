using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Presentation;
using RiseAndSwine.Replay;
using UnityEngine;
using UnityEngine.InputSystem;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace RiseAndSwine.Ui
{
	public partial class GuiManager
	{
		// Called for every pointer every frame (RayCast); cache the tag lookup and
		// redo it when the camera goes away or a new scene was loaded.
		public Camera FindCamera()
		{
			if (m_hudCamera != null && m_hudCameraScene == GuiManager.s_sceneLoadCount && m_hudCamera.isActiveAndEnabled)
			{
				return m_hudCamera;
			}
			m_hudCamera = null;
			m_hudCameraScene = GuiManager.s_sceneLoadCount;
			GameObject cameraObject = GameObject.FindGameObjectWithTag("HUDCamera");
			if (cameraObject)
			{
				m_hudCamera = cameraObject.GetComponent<Camera>();
			}
			return m_hudCamera;
		}

		// Camera.main (cached by Unity) or, in scenes without one, the HUD camera.
		public static Camera MainOrHudCamera()
		{
			Camera mainCamera = Camera.main;
			if (mainCamera != null)
			{
				return mainCamera;
			}
			return (!(Singleton<GuiManager>.instance != null)) ? null : Singleton<GuiManager>.instance.FindCamera();
		}

		// Remembers the size the player gave the (resizable) window, so that leaving
		// full screen with F restores it. A size only counts once it has been stable
		// for half a second, and never right after a full-screen switch, which
		// filters out the intermediate sizes reported while macOS animates the window.
		private void TrackWindowedSize()
		{
			bool fullScreen = Screen.fullScreen;
			float unscaledTime = Time.unscaledTime;
			if (fullScreen != m_lastFullScreen)
			{
				m_lastFullScreen = fullScreen;
				m_fullScreenChangeTime = unscaledTime;
			}
			if (!DeviceInfo.IsDesktop || fullScreen || unscaledTime - m_fullScreenChangeTime < 1f)
			{
				m_windowedCandidateWidth = -1;
				return;
			}
			int width = Screen.width;
			int height = Screen.height;
			if (width == m_originalResolutionWidth && height == m_originalResolutionHeight)
			{
				return;
			}
			if (width != m_windowedCandidateWidth || height != m_windowedCandidateHeight)
			{
				m_windowedCandidateWidth = width;
				m_windowedCandidateHeight = height;
				m_windowedCandidateTime = unscaledTime;
				return;
			}
			if (unscaledTime - m_windowedCandidateTime >= 0.5f)
			{
				m_originalResolutionWidth = width;
				m_originalResolutionHeight = height;
			}
		}

		public void AddLayer(HUDLayer layer)
		{
			float topLayerZ = GetTopLayerZ();
			Vector3 position = layer.transform.position;
			position.z = topLayerZ;
			layer.transform.position = position;
			m_layerBottomZ = position.z + 1f;
			m_layers.Add(layer);
			UpdateCameraZ();
		}

		public void RemoveLayer(HUDLayer layer)
		{
			m_layers.Remove(layer);
			if (m_layers.Count > 0)
			{
				m_layerBottomZ = m_layers[m_layers.Count - 1].transform.position.z + 1f;
			}
			UpdateCameraZ();
		}

		private float GetTopLayerZ()
		{
			if (m_layers.Count > 0)
			{
				HUDLayer topLayer = m_layers[m_layers.Count - 1];
				return topLayer.transform.position.z - topLayer.GetDepth() - 2f;
			}
			return 0f;
		}

		private void UpdateCameraZ()
		{
			float topLayerZ = GetTopLayerZ();
			Camera camera = FindCamera();
			if (camera)
			{
				Vector3 position = camera.transform.position;
				position.z = topLayerZ;
				camera.transform.position = position;
			}
		}

		public void SetFullscreen()
		{
			bool enterFullscreen = !Screen.fullScreen;
			if (enterFullscreen)
			{
				// m_originalResolution* now tracks the windowed size, so full screen
				// always uses the display's native resolution.
				Screen.SetResolution(Screen.currentResolution.width, Screen.currentResolution.height, true);
			}
			else
			{
				Screen.SetResolution(m_originalResolutionWidth, m_originalResolutionHeight, false);
			}
		}
	}
}
