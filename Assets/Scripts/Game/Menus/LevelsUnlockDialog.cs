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
		// The dialog sits this far in front of the HUD camera.
		private const float DialogForwardDistance = 5f;

		// Every fifth level is a star level, so an episode has four normal
		// levels for each star level.
		private const int StarLevelInterval = 5;

		// The 10-level unlock pack, and the offset of its last level from its
		// first.
		private const int UnlockPackSize = 10;

		private const int LastLevelOffsetInPack = UnlockPackSize - 1;

		public static GameObject Create()
		{
			Object dialogPrefab = Resources.Load("UI/PageLevelsLocked");
			GameObject dialogObject = Instantiate(dialogPrefab) as GameObject;
			dialogObject.name = "RegistrationDialog";
			GameObject hudCameraObject = GameObject.FindGameObjectWithTag("HUDCamera");
			dialogObject.transform.position = hudCameraObject.transform.position + Vector3.forward * DialogForwardDistance;
			if (Singleton<GameManager>.Instance.LevelCount - Singleton<GameManager>.Instance.LevelCount / StarLevelInterval < GameProgress.GetMinimumLockedLevel(Singleton<GameManager>.Instance.CurrentEpisodeIndex) + UnlockPackSize)
			{
				dialogObject.transform.FindChildRecursively("BuyButton10").gameObject.SetActive(false);
				dialogObject.transform.FindChildRecursively("BuyButtonWholeEpisode").gameObject.SetActive(false);
				dialogObject.transform.FindChildRecursively("DescriptionText10").gameObject.SetActive(false);
				dialogObject.transform.FindChildRecursively("DescriptionTextWhole").gameObject.SetActive(false);
				dialogObject.transform.FindChildRecursively("SmokeParticles10").gameObject.SetActive(false);
				dialogObject.transform.FindChildRecursively("SmokeParticlesWhole").gameObject.SetActive(false);
				dialogObject.transform.FindChildRecursively("BuyButton9").gameObject.SetActive(true);
				dialogObject.transform.FindChildRecursively("DescriptionTextWhole").gameObject.SetActive(false);
				dialogObject.transform.FindChildRecursively("DescriptionText9").gameObject.SetActive(true);
				dialogObject.transform.FindChildRecursively("SmokeParticles9").gameObject.SetActive(true);
			}
			return dialogObject;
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
			TextMeshPro textMesh = textObject.GetComponent<TextMeshPro>();
			if (textMesh.text.Contains("%"))
			{
				if (isButton)
				{
					textMesh.text = textMesh.text.Replace("%3", gameObject.transform.FindChildRecursively("PriceText").GetComponent<TextMeshPro>().text);
				}
				string minimumLevelText = GameProgress.GetMinimumLockedLevel(Singleton<GameManager>.Instance.CurrentEpisodeIndex).ToString();
				textMesh.text = textMesh.text.Replace("%1", minimumLevelText);
				string maxLevelText = Mathf.Min(Singleton<GameManager>.Instance.LevelCount - Singleton<GameManager>.Instance.LevelCount / StarLevelInterval, int.Parse(minimumLevelText) + LastLevelOffsetInPack).ToString();
				textMesh.text = textMesh.text.Replace("%2", maxLevelText);
				if (minimumLevelText == maxLevelText)
				{
					textMesh.text = textMesh.text.Replace("s " + maxLevelText + "-" + maxLevelText, " " + maxLevelText);
					textMesh.text = textMesh.text.Replace(maxLevelText + "-" + maxLevelText, maxLevelText);
				}
			}
		}

		public bool isButton;
	}
}
