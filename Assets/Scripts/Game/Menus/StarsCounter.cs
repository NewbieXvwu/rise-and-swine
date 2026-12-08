using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using RiseAndSwine.Saves;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class StarsCounter : WPFMonoBehaviour
	{
		private void Awake()
		{
			StarBox.onCollected += BoxCollected;
			PartBox.onCollected += BoxCollected;
			starsCounterText = transform.Find("AnimationNode/StarsCounter").GetComponent<TextMeshPro>();
			starsCounterTextShadow = transform.Find("AnimationNode/StarsCounter/StarsCounterShadow").GetComponent<TextMeshPro>();
			if (WPFMonoBehaviour.levelManager.IsSandbox)
			{
				SandboxLevels.LevelData levelData = WPFMonoBehaviour.gameData.m_sandboxLevels.GetLevelData(Singleton<GameManager>.Instance.CurrentLevelIdentifier);
				maxStars = ((levelData == null) ? "20" : levelData.m_starBoxCount.ToString());
			}
			UpdateBoxCount();
		}

		private void OnDestroy()
		{
			StarBox.onCollected -= BoxCollected;
			PartBox.onCollected -= BoxCollected;
		}

		private void UpdateBoxCount()
		{
			int collectedStars = GameProgress.SandboxStarCount(Singleton<GameManager>.Instance.CurrentSceneName);
			starsCounterText.text = ((collectedStars >= 10) ? (collectedStars + "/" + maxStars) : string.Concat(new object[]
			{
				"0",
				collectedStars,
				"/",
				maxStars
			}));
			starsCounterTextShadow.text = starsCounterText.text;
		}

		private void BoxCollected()
		{
			UpdateBoxCount();
			PlayAnimationNode();
			transform.Find("StarburstEffect").GetComponent<ParticleSystem>().Play();
		}

		private void OnEnable()
		{
			gameObject.SetActive(WPFMonoBehaviour.levelManager.IsSandbox);
		}

		private TextMeshPro starsCounterTextShadow;

		private TextMeshPro starsCounterText;

		private string maxStars;
		private void PlayAnimationNode()
		{
			Transform node = transform.Find("AnimationNode");
			// A missing node is reported below, with the clip that cannot play.
			AnimationPlayback playback = node ? node.GetComponent<AnimationPlayback>() : null;
			if (!node || !playback || !playback.Play())
			{
				Debug.LogError(node ? "Could not play the AnimationNode clip." : "StarsCounter has no AnimationNode child.", this);
			}
		}

	}
}
