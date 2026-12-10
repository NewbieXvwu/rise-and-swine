using System.Collections.Generic;
using UnityEngine;
using RiseAndSwine.Modding;
using RiseAndSwine.Core;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;

namespace RiseAndSwine.Construction
{
	/// <summary>The build screen's toolbox button: it slides the toolbox out and back in.</summary>
	public class ToolboxButton : SliderButton
	{
		// A part icon placed in the toolbox starts at this scale.
		private const float PlacedIconScale = 0.2f;

		public bool ToolboxOpen
		{
			get
			{
				return isButtonOut;
			}
		}

		private void OnEnable()
		{
			InitPlaybackStates(isButtonOut, new PlaybackState[]
			{
				GetComponent<AnimationPlayback>()["ToolBoxButtonSlide"],
				m_button.GetComponent<AnimationPlayback>()["ToolBoxButton"]
			});
			m_button.transform.Find("Gear").transform.rotation = Quaternion.identity;
			EnableRendererRecursively(gameObject, isButtonOut);
			ActivateToggleList(!isButtonOut);
			m_powerupTutorialShown = GameProgress.GetBool(ProgressKeys.PowerupTutorialShown, false, GameProgress.Location.Local, null);
		}

		private void Reset()
		{
			for (int i = 0; i < transform.childCount; i++)
			{
				Transform child = transform.GetChild(i);
				Vector3 localPosition = child.localPosition;
				localPosition.x = (localPosition.y = 0f);
				child.localPosition = localPosition;
				child.localRotation = Quaternion.identity;
				child.localScale = Vector3.one * PlacedIconScale;
			}
			isButtonOut = false;
		}

		public void OnPressed()
		{
			if (GetComponent<AnimationPlayback>().IsPlaying)
			{
				return;
			}
			EnableRendererRecursively(gameObject, true);
			bool reverse = isButtonOut;
			InitPlaybackStates(reverse, new PlaybackState[]
			{
				GetComponent<AnimationPlayback>()["ToolBoxButtonSlide"],
				m_button.GetComponent<AnimationPlayback>()["ToolBoxButton"]
			});
			GetComponent<AnimationPlayback>().Play();
			m_button.GetComponent<AnimationPlayback>().Play();
			isButtonOut = !isButtonOut;
			if (isButtonOut)
			{
				ActivateToggleList(false);
			}
			if (!m_powerupTutorialShown && !WPFMonoBehaviour.levelManager.ShowPowerupTutorial)
			{
				WPFMonoBehaviour.levelManager.ShowPowerupTutorial = true;
				EventManager.Send(new UIEvent(UIEvent.Type.OpenTutorial));
				m_openList = true;
			}
		}

		private void Update()
		{
			if (!GetComponent<AnimationPlayback>().IsPlaying && lastIsPlaying && !isButtonOut)
			{
				ActivateToggleList(true);
			}
			if (m_openList)
			{
				Reset();
				OnPressed();
				m_openList = false;
			}
			lastIsPlaying = GetComponent<AnimationPlayback>().IsPlaying;
		}

		private void ActivateToggleList(bool state)
		{
			foreach (GameObject gameObject in m_toggleList)
			{
				gameObject.SetActive(state);
			}
		}

		private void InitPlaybackStates(bool reverse, params PlaybackState[] states)
		{
			foreach (PlaybackState state in states)
			{
				state.Speed = (float)((!reverse) ? 1 : -1);
				state.Time = ((!reverse) ? 0f : state.Length);
			}
		}

		private void EnableRendererRecursively(GameObject obj, bool enable)
		{
			if (obj.GetComponent<Renderer>())
			{
				obj.GetComponent<Renderer>().enabled = enable;
			}
			if (obj.GetComponent<Collider>())
			{
				obj.GetComponent<Collider>().enabled = enable;
			}
			for (int i = 0; i < obj.transform.childCount; i++)
			{
				EnableRendererRecursively(obj.transform.GetChild(i).gameObject, enable);
			}
		}

		public void OpenMenu()
		{
			ActivateToggleList(true);
		}

		public List<GameObject> m_toggleList = new List<GameObject>();

		public GameObject m_button;

		public GameObject m_scrollLeftButton;

		private bool isButtonOut;

		private bool lastIsPlaying;

		private bool m_powerupTutorialShown;

		private bool m_openList;
	}
}
