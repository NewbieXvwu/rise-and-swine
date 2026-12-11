using System.Collections;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class UnlockSandboxSequence : MonoBehaviour
	{
		private void Awake()
		{
			episodeSelector = CompactEpisodeSelector.Instance;
			if (buttonLock == null)
			{
				buttonLock = GetComponentInChildren<ButtonLock>();
			}
			SandboxLevelButton sandboxButton = GetComponent<SandboxLevelButton>();
			if (sandboxButton != null)
			{
				if (!GameProgress.GetSandboxUnlocked(sandboxButton.m_sandboxIdentifier))
				{
					GameProgress.SetSandboxUnlocked(sandboxButton.m_sandboxIdentifier, true);
				}
				buttonUnlockKey = string.Format("SandboxLevelButton_{0}", sandboxButton.m_sandboxIdentifier);
				bool sandboxUnlocked = GameProgress.GetFullVersionUnlocked() || GameProgress.GetSandboxUnlocked(sandboxButton.m_sandboxIdentifier) || (sandboxButton.m_sandboxIdentifier.Equals("S-F") && GameProgress.GetSandboxUnlocked("S-F"));
				if (sandboxUnlocked)
				{
					if (GameProgress.GetButtonUnlockState(buttonUnlockKey) == GameProgress.ButtonUnlockState.Locked)
					{
						episodeSelector.StartCoroutine(UnlockSequence());
					}
				}
				else
				{
					GameProgress.SetButtonUnlockState(buttonUnlockKey, GameProgress.ButtonUnlockState.Locked);
					Transform starSet = base.transform.Find("StarSet");
					if (starSet != null)
					{
						starSet.gameObject.SetActive(false);
					}
					else
					{
						Debug.LogError("UnlockSandboxSequence: no StarSet child", this);
					}
				}
				return;
			}
			SandboxSkullLevelButton skullButton = GetComponent<SandboxSkullLevelButton>();
			if (skullButton != null)
			{
				if (!GameProgress.GetSandboxUnlocked(skullButton.m_sandboxIdentifier))
				{
					GameProgress.SetSandboxUnlocked(skullButton.m_sandboxIdentifier, true);
				}
				buttonUnlockKey = string.Format("SandboxLevelButton_{0}", skullButton.m_sandboxIdentifier);
				bool skullUnlocked = GameProgress.GetFullVersionUnlocked() || GameProgress.GetSandboxUnlocked(skullButton.m_sandboxIdentifier);
				if (skullUnlocked)
				{
					if (GameProgress.GetButtonUnlockState(buttonUnlockKey) == GameProgress.ButtonUnlockState.Locked)
					{
						episodeSelector.StartCoroutine(UnlockSequence());
					}
					else
					{
						GameProgress.SetButtonUnlockState(buttonUnlockKey, GameProgress.ButtonUnlockState.Locked);
						Transform skullStarSet = transform.Find("StarSet");
						if (skullStarSet != null)
						{
							skullStarSet.gameObject.SetActive(false);
						}
						else
						{
							Debug.LogError("UnlockSandboxSequence: no StarSet child", this);
						}
					}
				}
			}
		}

		private IEnumerator UnlockSequence()
		{
			while (!episodeSelector.IsRotated)
			{
				yield return null;
			}
			if (GetComponent<EpisodeButton>())
			{
				episodeSelector.MoveToTarget(transform);
			}
			else
			{
				episodeSelector.MoveToTarget(transform.parent);
			}
			yield return new WaitForSeconds(0.5f);
			while (!episodeSelector.IsRotated)
			{
				yield return null;
			}
			GameProgress.UnlockButton(buttonUnlockKey);
			if (buttonLock != null)
			{
				buttonLock.NotifyUnlocked();
			}
			yield break;
		}

		public CompactEpisodeSelector episodeSelector;

		private SandboxSkullLevelButton sandboxSkullLevelButton;

		private ButtonLock buttonLock;

		private string buttonUnlockKey = string.Empty;
	}
}
