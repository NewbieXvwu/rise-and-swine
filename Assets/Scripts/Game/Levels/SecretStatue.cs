using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Presentation;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class SecretStatue : OneTimeCollectable
	{
		protected override void Start()
		{
			base.Start();
			pls = GetComponent<PointLightSource>();
			bool @bool = GameProgress.GetBool(ProgressKeys.SecretStatueDiscovered(Singleton<GameManager>.Instance.CurrentSceneName), false, GameProgress.Location.Local, null);
			if (@bool)
			{
				DisableGoal(true);
			}
		}

		private void OnTriggerEnter(Collider c)
		{
			CheckIfSeen(c);
		}

		private void OnTriggerStay(Collider c)
		{
			CheckIfSeen(c);
		}

		private void CheckIfSeen(Collider c)
		{
			if (disabled || WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Completed)
			{
				return;
			}
			LightTrigger component = c.GetComponent<LightTrigger>();
			if (component)
			{
				PointLightSource lightSource = component.LightSource;
				if (lightSource && lightSource.lightType == PointLightMask.LightType.PointLight)
				{
					Collect();
				}
				else if (lightSource.lightType == PointLightMask.LightType.BeamLight)
				{
					if (Vector3.Distance(transform.position, lightSource.beamArcCenter) < lightSource.colliderSize)
					{
						Collect();
					}
					else
					{
						float beamAngle = lightSource.beamAngle;
						Vector3 a = Vector3.up * transform.position.y + Vector3.right * transform.position.x;
						Vector3 b = Vector3.up * c.transform.position.y + Vector3.right * c.transform.position.x;
						Vector3 from = a - b;
						float num = Vector3.Angle(from, lightSource.transform.up);
						if (num < beamAngle * 0.5f)
						{
							Collect();
						}
					}
				}
			}
		}

		protected override void DisableGoal(bool disable = true)
		{
			disabled = disable;
			for (int i = 0; i < components.Length; i++)
			{
				if (components[i] is Collider)
				{
					(components[i] as Collider).enabled = !disable;
				}
			}
			pls.usesCurves = !disable;
			pls.isEnabled = disable;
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
			instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.secretStatueFound);
			Singleton<PlayerProgress>.Instance.AddExperience(PlayerProgress.ExperienceType.HiddenStatueFound);
			if (GameProgress.SecretStatueCount() == GameProgress.MaxStatueCount())
			{
				Singleton<PlayerProgress>.Instance.AddExperience(PlayerProgress.ExperienceType.AllHiddenStatuesFound);
			}
			collected = true;
			pls.isEnabled = collected;
			OnCollected();
		}

		public override void OnCollected()
		{
			StartCoroutine(ShowPopup());
			GameProgress.SetBool(ProgressKeys.SecretStatueDiscovered(Singleton<GameManager>.Instance.CurrentSceneName), true, GameProgress.Location.Local);
			GameProgress.AddSecretStatue();
		}

		private IEnumerator ShowPopup()
		{
			yield return new WaitForSeconds(0.5f);
			Instantiate<GameObject>(statuePopup.gameObject, WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * 50f, Quaternion.identity);
			yield break;
		}

		protected override string GetNameKey()
		{
			return string.Empty;
		}

		[SerializeField]
		private GameObject statuePopup;

		private PointLightSource pls;
	}
}
