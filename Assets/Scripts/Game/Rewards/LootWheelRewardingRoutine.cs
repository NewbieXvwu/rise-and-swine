using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Presentation;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class LootWheelRewardingRoutine : WPFMonoBehaviour
	{
		// The two confetti emitters sit at one third and two thirds of a unit
		// to the right of the reward.
		private const float Confetti1OffsetX = 0.333333343f;

		private const float Confetti2OffsetX = 0.6666667f;

		// The background mask is placed just behind the reward.
		private const float BackgroundMaskDepth = 0.1f;

		// The reward icon is placed just in front of its background.
		private const float IconDepth = 0.1f;

		private void Awake()
		{
			m_horns = transform.Find("Horns");
			m_hornAnimations = m_horns.GetComponentsInChildren<SpineCompactPlayback>();
			m_hornRenderers = m_horns.gameObject.GetComponentsInChildren<Renderer>();
			if (m_hornAnimations.Length > 0)
			{
				if (m_hornAnimations[0].State == null) m_hornAnimations[0].Initialize(true);
				m_hornAnimations[0].State.Event += OnAnimationEvent;
			}
			else
			{
				Debug.LogError("Loot wheel reward on " + name + " has no horn player.", this);
			}
			m_horns.gameObject.SetActive(false);
			m_rewardParticleSystem = CreateParticles(m_rewardParticles, Vector3.zero, transform);
			m_rewardParticleSystem.Stop();
			ParticleSystem.MainModule rewardMain = m_rewardParticleSystem.main;
			rewardMain.playOnAwake = false;
			m_confetti1ParticleSystem = CreateParticles(m_confettiParticles, new Vector3(Confetti1OffsetX, 0f), transform);
			ParticleSystem.MainModule confetti1Main = m_confetti1ParticleSystem.main;
			confetti1Main.playOnAwake = false;
			m_confetti1ParticleSystem.Stop();
			m_confetti2ParticleSystem = CreateParticles(m_confettiParticles, new Vector3(Confetti2OffsetX, 0f), transform);
			ParticleSystem.MainModule confetti2Main = m_confetti2ParticleSystem.main;
			confetti2Main.playOnAwake = false;
			m_confetti2ParticleSystem.Stop();
			if (m_rewardAnimation.State == null)
			{
				m_rewardAnimation.Initialize(true);
			}
			m_rewardAnimation.State.Event += OnAnimationEvent;
			m_backgroundDictionary = new Dictionary<BackgroundType, GameObject>
			{
				{
					LootWheelRewardingRoutine.BackgroundType.Epic,
					m_epicRewardBackground
				},
				{
					LootWheelRewardingRoutine.BackgroundType.Rare,
					m_rareRewardBackground
				},
				{
					LootWheelRewardingRoutine.BackgroundType.Common,
					m_commonRewardBackground
				},
				{
					LootWheelRewardingRoutine.BackgroundType.Regular,
					m_regularRewardBackground
				}
			};
		}

		private ParticleSystem CreateParticles(GameObject prefab, Vector3 screenPosition, Transform parent)
		{
			GameObject particle = Instantiate<GameObject>(prefab);
			LayerHelper.SetSortingLayer(particle, "Popup", true);
			LayerHelper.SetLayer(particle, base.gameObject.layer, true);
			LayerHelper.SetOrderInLayer(particle, 1, true);
			Vector3 worldPosition = WPFMonoBehaviour.hudCamera.ViewportToWorldPoint(screenPosition);
			particle.transform.position = worldPosition;
			particle.transform.parent = parent;
			Vector3 particleLocalPosition = particle.transform.localPosition;
			particleLocalPosition.z = 0f;
			particle.transform.localPosition = particleLocalPosition;
			particle.transform.rotation = Quaternion.identity;
			return particle.GetComponent<ParticleSystem>();
		}

		private void OnEnable()
		{
			Singleton<GuiManager>.Instance.GrabPointer(this);
			Singleton<KeyListener>.Instance.GrabFocus(this);
			KeyListener.keyReleased += HandleKeyReleased;
		}

		private void OnDisable()
		{
			if (Singleton<GuiManager>.IsInstantiated())
			{
				Singleton<GuiManager>.Instance.ReleasePointer(this);
			}
			if (Singleton<KeyListener>.IsInstantiated())
			{
				Singleton<KeyListener>.Instance.ReleaseFocus(this);
			}
			KeyListener.keyReleased -= HandleKeyReleased;
			StopAllCoroutines();
			m_horns.gameObject.SetActive(false);
			if (m_icon)
			{
				Destroy(m_icon);
			}
			if (m_onClosed != null)
			{
				m_onClosed();
				m_onClosed = null;
			}
			foreach (SpineCompactPlayback horn in m_hornAnimations)
			{
				if (horn) horn.State?.ClearTracks();
			}
			if (m_rewardAnimation != null && m_rewardAnimation.State != null)
			{
				m_rewardAnimation.State.End -= OnAnimationEnd;
			}
		}

		public void OnPressed()
		{
			if (!gameObject.activeSelf)
			{
				return;
			}
			gameObject.SetActive(false);
			BackgroundMask.Show(false, this, string.Empty, null, default(Vector3), false);
			if (m_onClosed != null)
			{
				m_onClosed();
			}
		}

		public void ShowRewarding(bool showHorns, int rewardAmount, GameObject target, BackgroundType bgType, Action OnEnd)
		{
			gameObject.SetActive(true);
			ShowHorns(showHorns);
			BackgroundMask.Show(true, this, "Popup", transform, Vector3.forward * BackgroundMaskDepth, false);
			m_icon = ConstructIcon(target, bgType, rewardAmount);
			m_icon.transform.parent = m_targetPosition;
			m_icon.transform.localPosition = Vector3.zero;
			m_icon.transform.localRotation = Quaternion.identity;
			m_icon.transform.localScale = Vector3.one;
			m_onClosed = OnEnd;
			ShowAnimation();
		}

		private GameObject ConstructIcon(GameObject target, BackgroundType bgType, int rewardAmount)
		{
			GameObject background = new GameObject();
			background = Instantiate<GameObject>(m_backgroundDictionary[bgType]);
			target.transform.parent = background.transform;
			target.transform.localPosition = Vector3.back * IconDepth;
			target.transform.localRotation = Quaternion.identity;
			target.transform.localScale = Vector3.one;
			if (bgType == LootWheelRewardingRoutine.BackgroundType.Regular)
			{
				Transform label = background.transform.Find("Label");
				Transform textContainer = background.transform.Find("Text");
				if (rewardAmount > 1)
				{
					TextMeshPro[] textMeshes = textContainer.gameObject.GetComponentsInChildren<TextMeshPro>();
					for (int i = 0; i < textMeshes.Length; i++)
					{
						textMeshes[i].text = rewardAmount.ToString();
					}
				}
				else
				{
					label.gameObject.SetActive(false);
					textContainer.gameObject.SetActive(false);
				}
			}
			return background;
		}

		private void ShowAnimation()
		{
			m_rewardAnimation.State.ClearTracks();
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.lootWheelPrizeFly);
			m_rewardAnimation.State.AddAnimation(0, m_rewardAnimationName, false, 0f);
			m_rewardAnimation.State.End += OnAnimationEnd;
		}

		private void OnAnimationEnd(SpineCompactAnimationState state, int trackIndex)
		{
			HandleAnimationEnd();
		}

		private void HandleAnimationEnd()
		{
			if (m_icon != null)
			{
				m_rewardParticleSystem.transform.position = m_icon.transform.position;
				m_rewardParticleSystem.Play();
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.bonusBoxCollected);
				ParticleSystem.MainModule main = m_rewardParticleSystem.main;
				StartCoroutine(CoroutineRunner.DelayActionSequence(delegate
				{
					OnPressed();
				}, main.startLifetimeMultiplier + main.duration, false));
			}
		}

		private void OnAnimationEvent(SpineCompactAnimationState state, int trackIndex, SpineCompactEvent e)
		{
			HandleAnimationEvent(e.Name);
		}

		private void HandleAnimationEvent(string eventName)
		{
			if (eventName != null)
			{
				if (!(eventName == "ground_hit"))
				{
					if (!(eventName == "confetti1"))
					{
						if (!(eventName == "confetti2"))
						{
							if (eventName == "jump")
							{
								AudioSource[] rewardBounce = WPFMonoBehaviour.gameData.commonAudioCollection.rewardBounce;
								Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(rewardBounce[UnityEngine.Random.Range(0, rewardBounce.Length)]);
							}
						}
						else
						{
							m_confetti2ParticleSystem.Play();
						}
					}
					else
					{
						m_confetti1ParticleSystem.Play();
					}
				}
				else
				{
					AudioSource[] cratePillowHit = WPFMonoBehaviour.gameData.commonAudioCollection.cratePillowHit;
					Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(cratePillowHit[UnityEngine.Random.Range(0, cratePillowHit.Length)]);
				}
			}
		}

		private void ShowHorns(bool show)
		{
			m_horns.gameObject.SetActive(show);
			if (!show)
			{
				return;
			}
			StartCoroutine(ShowHorns());
		}

		private IEnumerator ShowHorns()
		{
			for (int i = 0; i < m_hornRenderers.Length; i++)
			{
				m_hornRenderers[i].enabled = false;
			}
			foreach (SpineCompactPlayback horn in m_hornAnimations)
			{
				horn.State.ClearTracks();
				horn.State.AddAnimation(0, m_hornAnimation, false, 0f);
			}
			yield return null;
			for (int k = 0; k < m_hornRenderers.Length; k++)
			{
				m_hornRenderers[k].enabled = true;
			}
			yield return new WaitForSeconds(1f);
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.winTrumpet[0]);
			yield break;
		}

		private void HandleKeyReleased(KeyCode key)
		{
			if (key == KeyCode.Escape)
			{
				OnPressed();
			}
		}

		[FormerlySerializedAs("showTime")]
		[SerializeField]
		private float m_showTime;

		[FormerlySerializedAs("targetPosition")]
		[SerializeField]
		private Transform m_targetPosition;

		[FormerlySerializedAs("hornAnimation")]
		[SerializeField]
		private string m_hornAnimation;

		[FormerlySerializedAs("rewardAnimationName")]
		[SerializeField]
		private string m_rewardAnimationName;

		[FormerlySerializedAs("rewardParticles")]
		[SerializeField]
		private GameObject m_rewardParticles;

		[FormerlySerializedAs("confettiParticles")]
		[SerializeField]
		private GameObject m_confettiParticles;

		[FormerlySerializedAs("rewardAnimation")]
		[SerializeField]
		private SpineCompactPlayback m_rewardAnimation;

		[FormerlySerializedAs("epicRewardBackground")]
		[SerializeField]
		private GameObject m_epicRewardBackground;

		[FormerlySerializedAs("rareRewardBackground")]
		[SerializeField]
		private GameObject m_rareRewardBackground;

		[FormerlySerializedAs("commonRewardBackground")]
		[SerializeField]
		private GameObject m_commonRewardBackground;

		[FormerlySerializedAs("regularRewardBackground")]
		[SerializeField]
		private GameObject m_regularRewardBackground;

		private Transform m_horns;

		private GameObject m_icon;

		private SpineCompactPlayback[] m_hornAnimations = Array.Empty<SpineCompactPlayback>();

		private Renderer[] m_hornRenderers;

		private ParticleSystem m_rewardParticleSystem;

		private ParticleSystem m_confetti1ParticleSystem;

		private ParticleSystem m_confetti2ParticleSystem;

		private Dictionary<BackgroundType, GameObject> m_backgroundDictionary;

		private Action m_onClosed;

		public enum BackgroundType
		{
			Epic,
			Rare,
			Common,
			Regular
		}
	}
}
