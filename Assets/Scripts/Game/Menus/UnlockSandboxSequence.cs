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
			SandboxLevelButton component = GetComponent<SandboxLevelButton>();
			if (component != null)
			{
				if (!GameProgress.GetSandboxUnlocked(component.m_sandboxIdentifier))
				{
					GameProgress.SetSandboxUnlocked(component.m_sandboxIdentifier, true);
				}
				buttonUnlockKey = string.Format("SandboxLevelButton_{0}", component.m_sandboxIdentifier);
				bool flag = GameProgress.GetFullVersionUnlocked() || GameProgress.GetSandboxUnlocked(component.m_sandboxIdentifier) || (component.m_sandboxIdentifier.Equals("S-F") && GameProgress.GetSandboxUnlocked("S-F"));
				if (flag)
				{
					if (GameProgress.GetButtonUnlockState(buttonUnlockKey) == GameProgress.ButtonUnlockState.Locked)
					{
						episodeSelector.StartCoroutine(UnlockSequence());
					}
				}
				else
				{
					GameProgress.SetButtonUnlockState(buttonUnlockKey, GameProgress.ButtonUnlockState.Locked);
					Transform transform = base.transform.Find("StarSet");
					if (transform != null)
					{
						transform.gameObject.SetActive(false);
					}
				}
				return;
			}
			SandboxSkullLevelButton component2 = GetComponent<SandboxSkullLevelButton>();
			if (component2 != null)
			{
				if (!GameProgress.GetSandboxUnlocked(component2.m_sandboxIdentifier))
				{
					GameProgress.SetSandboxUnlocked(component2.m_sandboxIdentifier, true);
				}
				buttonUnlockKey = string.Format("SandboxLevelButton_{0}", component2.m_sandboxIdentifier);
				bool flag2 = GameProgress.GetFullVersionUnlocked() || GameProgress.GetSandboxUnlocked(component2.m_sandboxIdentifier);
				if (flag2)
				{
					if (GameProgress.GetButtonUnlockState(buttonUnlockKey) == GameProgress.ButtonUnlockState.Locked)
					{
						episodeSelector.StartCoroutine(UnlockSequence());
					}
					else
					{
						GameProgress.SetButtonUnlockState(buttonUnlockKey, GameProgress.ButtonUnlockState.Locked);
						Transform transform2 = transform.Find("StarSet");
						if (transform2 != null)
						{
							transform2.gameObject.SetActive(false);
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
