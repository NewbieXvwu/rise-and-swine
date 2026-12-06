using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class LevelsUnlockDialog : MonoBehaviour, ITextObjectUpdatedReceiver
	{
		public static GameObject Create()
		{
			Object original = Resources.Load("UI/PageLevelsLocked");
			GameObject gameObject = Instantiate(original) as GameObject;
			gameObject.name = "RegistrationDialog";
			GameObject gameObject2 = GameObject.FindGameObjectWithTag("HUDCamera");
			gameObject.transform.position = gameObject2.transform.position + Vector3.forward * 5f;
			if (Singleton<GameManager>.Instance.LevelCount - Singleton<GameManager>.Instance.LevelCount / 5 < GameProgress.GetMinimumLockedLevel(Singleton<GameManager>.Instance.CurrentEpisodeIndex) + 10)
			{
				gameObject.transform.FindChildRecursively("BuyButton10").gameObject.SetActive(false);
				gameObject.transform.FindChildRecursively("BuyButtonWholeEpisode").gameObject.SetActive(false);
				gameObject.transform.FindChildRecursively("DescriptionText10").gameObject.SetActive(false);
				gameObject.transform.FindChildRecursively("DescriptionTextWhole").gameObject.SetActive(false);
				gameObject.transform.FindChildRecursively("SmokeParticles10").gameObject.SetActive(false);
				gameObject.transform.FindChildRecursively("SmokeParticlesWhole").gameObject.SetActive(false);
				gameObject.transform.FindChildRecursively("BuyButton9").gameObject.SetActive(true);
				gameObject.transform.FindChildRecursively("DescriptionTextWhole").gameObject.SetActive(false);
				gameObject.transform.FindChildRecursively("DescriptionText9").gameObject.SetActive(true);
				gameObject.transform.FindChildRecursively("SmokeParticles9").gameObject.SetActive(true);
			}
			return gameObject;
		}

		private void OnEnable()
		{
			Singleton<GuiManager>.Instance.GrabPointer(this);
			Singleton<KeyListener>.Instance.GrabFocus(this);
			KeyListener.keyReleased += HandleKeyReleased;
		}

		private void OnDisable()
		{
			Singleton<GuiManager>.Instance.ReleasePointer(this);
			Singleton<KeyListener>.Instance.ReleaseFocus(this);
			KeyListener.keyReleased -= HandleKeyReleased;
		}

		private void HandleKeyReleased(KeyCode obj)
		{
			if (obj == KeyCode.Escape)
			{
				DismissDialog();
			}
		}

		public void DismissDialog()
		{
			if (isButton)
			{
				return;
			}
			Destroy(gameObject);
		}

		private void HandleKeyPressed(KeyCode key)
		{
			if (key == KeyCode.Escape)
			{
				DismissDialog();
			}
		}

		public void TextUpdated(GameObject textObject)
		{
			TextMeshPro component = textObject.GetComponent<TextMeshPro>();
			if (component.text.Contains("%"))
			{
				if (isButton)
				{
					component.text = component.text.Replace("%3", gameObject.transform.FindChildRecursively("PriceText").GetComponent<TextMeshPro>().text);
				}
				string text = GameProgress.GetMinimumLockedLevel(Singleton<GameManager>.Instance.CurrentEpisodeIndex).ToString();
				component.text = component.text.Replace("%1", text);
				string text2 = Mathf.Min(Singleton<GameManager>.Instance.LevelCount - Singleton<GameManager>.Instance.LevelCount / 5, int.Parse(text) + 9).ToString();
				component.text = component.text.Replace("%2", text2);
				if (text == text2)
				{
					component.text = component.text.Replace("s " + text2 + "-" + text2, " " + text2);
					component.text = component.text.Replace(text2 + "-" + text2, text2);
				}
			}
		}

		public bool isButton;
	}
}
