using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class SecretPlace : OneTimeCollectable
	{
		// The secret place grows for this long when collected, and its popup
		// sits this far in front of the HUD camera.
		private const float GrowTime = 0.2f;
		private const float PopupDepth = 50f;

		protected override void Start()
		{
			base.Start();
			m_disablingGoal = false;
			bool @bool = GameProgress.GetBool(ProgressKeys.SecretPlaceDiscovered(Singleton<GameManager>.Instance.CurrentSceneName), false, GameProgress.Location.Local, null);
			if (@bool)
			{
				DisableGoal(true);
			}
		}

		public override void Collect()
		{
			if (collected)
			{
				return;
			}
			if (collectedEffect)
			{
				Instantiate<ParticleSystem>(collectedEffect, transform.position, transform.rotation);
			}
			AudioManager instance = Singleton<AudioManager>.Instance;
			instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.bonusBoxCollected);
			Singleton<PlayerProgress>.Instance.AddExperience(PlayerProgress.ExperienceType.HiddenSkullFound);
			if (GameProgress.SecretSkullCount() == GameProgress.MaxSkullCount())
			{
				Singleton<PlayerProgress>.Instance.AddExperience(PlayerProgress.ExperienceType.AllHiddenSkullsFound);
			}
			collected = true;
			m_disablingGoal = true;
			m_animationTimer = 0f;
			OnCollected();
		}

		private void Update()
		{
			if (m_disablingGoal)
			{
				m_animationTimer += Time.deltaTime;
				if (m_animationTimer < GrowTime)
				{
					transform.localScale += Vector3.one * Time.deltaTime;
				}
				else if (m_animationTimer < 1f)
				{
					transform.localScale -= Vector3.one * Time.deltaTime;
				}
				else
				{
					DisableGoal(true);
					m_disablingGoal = false;
				}
			}
		}

		public override void OnCollected()
		{
			StartCoroutine(ShowPopup());
			GameProgress.SetBool(ProgressKeys.SecretPlaceDiscovered(Singleton<GameManager>.Instance.CurrentSceneName), true, GameProgress.Location.Local);
			GameProgress.AddSecretSkull();
		}

		private IEnumerator ShowPopup()
		{
			yield return new WaitForSeconds(0.5f);
			Instantiate<GameObject>(m_skullPopup.gameObject, WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * PopupDepth, Quaternion.identity);
			yield break;
		}

		protected override string GetNameKey()
		{
			return string.Empty;
		}

		private bool m_disablingGoal;

		private float m_animationTimer;

		[SerializeField]
		private SkullPopup m_skullPopup;
	}
}
