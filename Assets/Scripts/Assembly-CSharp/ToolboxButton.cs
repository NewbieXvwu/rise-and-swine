using System.Collections.Generic;
using UnityEngine;

public class ToolboxButton : SliderButton
{
	public bool ToolboxOpen
	{
		get
		{
			return isButtonOut;
		}
	}

	private void OnEnable()
	{
		InitAnimationStates(isButtonOut, new AnimationState[]
		{
			base.GetComponent<Animation>()["ToolBoxButtonSlide"],
			m_button.GetComponent<Animation>()["ToolBoxButton"]
		});
		m_button.transform.Find("Gear").transform.rotation = Quaternion.identity;
		EnableRendererRecursively(base.gameObject, isButtonOut);
		ActivateToggleList(!isButtonOut);
		m_powerupTutorialShown = GameProgress.GetBool("PowerupTutorialShown", false, GameProgress.Location.Local, null);
	}

	private void Reset()
	{
		for (int i = 0; i < base.transform.childCount; i++)
		{
			Transform child = base.transform.GetChild(i);
			Vector3 localPosition = child.localPosition;
			localPosition.x = (localPosition.y = 0f);
			child.localPosition = localPosition;
			child.localRotation = Quaternion.identity;
			child.localScale = Vector3.one * 0.2f;
		}
		isButtonOut = false;
	}

	public void OnPressed()
	{
		if (base.GetComponent<Animation>().isPlaying)
		{
			return;
		}
		EnableRendererRecursively(base.gameObject, true);
		bool reverse = isButtonOut;
		InitAnimationStates(reverse, new AnimationState[]
		{
			base.GetComponent<Animation>()["ToolBoxButtonSlide"],
			m_button.GetComponent<Animation>()["ToolBoxButton"]
		});
		base.GetComponent<Animation>().Play();
		m_button.GetComponent<Animation>().Play();
		isButtonOut = !isButtonOut;
		if (isButtonOut)
		{
			ActivateToggleList(false);
		}
		if (!m_powerupTutorialShown && !WPFMonoBehaviour.levelManager.m_showPowerupTutorial)
		{
			WPFMonoBehaviour.levelManager.m_showPowerupTutorial = true;
			EventManager.Send(new UIEvent(UIEvent.Type.OpenTutorial));
			m_openList = true;
		}
	}

	private void Update()
	{
		if (!base.GetComponent<Animation>().isPlaying && lastIsPlaying && !isButtonOut)
		{
			ActivateToggleList(true);
		}
		if (m_openList)
		{
			Reset();
			OnPressed();
			m_openList = false;
		}
		lastIsPlaying = base.GetComponent<Animation>().isPlaying;
	}

	private void ActivateToggleList(bool state)
	{
		foreach (GameObject gameObject in m_toggleList)
		{
			gameObject.SetActive(state);
		}
	}

	private void InitAnimationStates(bool reverse, params AnimationState[] states)
	{
		foreach (AnimationState animationState in states)
		{
			animationState.speed = (float)((!reverse) ? 1 : -1);
			animationState.time = ((!reverse) ? 0f : animationState.length);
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

	private const string AnimName = "ToolBoxButtonSlide";

	private const string ToolBoxAnimName = "ToolBoxButton";

	private bool m_powerupTutorialShown;

	private bool m_openList;
}
