using System;
using System.Collections;
using System.Collections.Generic;
using Spine.Unity;
using TMPro;
using UnityEngine;

public class LootWheelRewardingRoutine : WPFMonoBehaviour
{
	private void Awake()
	{
		horns = transform.Find("Horns");
		hornAnimations = horns.GetComponentsInChildren<SpineCompactPlayback>();
		hornRenderers = horns.gameObject.GetComponentsInChildren<Renderer>();
		if (hornAnimations.Length > 0)
		{
			if (hornAnimations[0].State == null) hornAnimations[0].Initialize(true);
			hornAnimations[0].State.Event += OnAnimationEvent;
		}
		else
		{
			// The LootWheel_Baked pilot still carries its original horn players.
			legacyHornAnimations = horns.GetComponentsInChildren<SkeletonAnimation>();
			if (legacyHornAnimations.Length > 0)
			{
				if (legacyHornAnimations[0].state == null) legacyHornAnimations[0].Initialize(true);
				legacyHornAnimations[0].state.Event += OnAnimationEvent;
			}
			else
			{
				Debug.LogError("Loot wheel reward on " + name + " has no horn player.", this);
			}
		}
		horns.gameObject.SetActive(false);
		rewardParticleSystem = CreateParticles(rewardParticles, Vector3.zero, transform);
		rewardParticleSystem.Stop();
		ParticleSystem.MainModule rewardMain = rewardParticleSystem.main;
		rewardMain.playOnAwake = false;
		confetti1ParticleSystem = CreateParticles(confettiParticles, new Vector3(0.333333343f, 0f), transform);
		ParticleSystem.MainModule confetti1Main = confetti1ParticleSystem.main;
		confetti1Main.playOnAwake = false;
		confetti1ParticleSystem.Stop();
		confetti2ParticleSystem = CreateParticles(confettiParticles, new Vector3(0.6666667f, 0f), transform);
		ParticleSystem.MainModule confetti2Main = confetti2ParticleSystem.main;
		confetti2Main.playOnAwake = false;
		confetti2ParticleSystem.Stop();
		if (rewardAnimation.State == null)
		{
			rewardAnimation.Initialize(true);
		}
		rewardAnimation.State.Event += OnAnimationEvent;
		backgroundDictionary = new Dictionary<BackgroundType, GameObject>
		{
			{
				LootWheelRewardingRoutine.BackgroundType.Epic,
				epicRewardBackground
			},
			{
				LootWheelRewardingRoutine.BackgroundType.Rare,
				rareRewardBackground
			},
			{
				LootWheelRewardingRoutine.BackgroundType.Common,
				commonRewardBackground
			},
			{
				LootWheelRewardingRoutine.BackgroundType.Regular,
				regularRewardBackground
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
		horns.gameObject.SetActive(false);
		if (icon)
		{
			Destroy(icon);
		}
		if (onClosed != null)
		{
			onClosed();
			onClosed = null;
		}
		foreach (SpineCompactPlayback horn in hornAnimations)
		{
			if (horn) horn.State?.ClearTracks();
		}
		foreach (SkeletonAnimation horn in legacyHornAnimations)
		{
			if (horn) horn.state?.ClearTracks();
		}
		if (rewardAnimation != null && rewardAnimation.State != null)
		{
			rewardAnimation.State.End -= OnAnimationEnd;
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
		if (onClosed != null)
		{
			onClosed();
		}
	}

	public void ShowRewarding(bool showHorns, int rewardAmount, GameObject target, BackgroundType bgType, Action OnEnd)
	{
		gameObject.SetActive(true);
		ShowHorns(showHorns);
		BackgroundMask.Show(true, this, "Popup", transform, Vector3.forward * 0.1f, false);
		icon = ConstructIcon(target, bgType, rewardAmount);
		icon.transform.parent = targetPosition;
		icon.transform.localPosition = Vector3.zero;
		icon.transform.localRotation = Quaternion.identity;
		icon.transform.localScale = Vector3.one;
		onClosed = OnEnd;
		ShowAnimation();
	}

	private GameObject ConstructIcon(GameObject target, BackgroundType bgType, int rewardAmount)
	{
		GameObject background = new GameObject();
		background = Instantiate<GameObject>(backgroundDictionary[bgType]);
		target.transform.parent = background.transform;
		target.transform.localPosition = Vector3.back * 0.1f;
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
		rewardAnimation.State.ClearTracks();
		Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.lootWheelPrizeFly);
		rewardAnimation.State.AddAnimation(0, rewardAnimationName, false, 0f);
		rewardAnimation.State.End += OnAnimationEnd;
	}

	private void OnAnimationEnd(SpineCompactAnimationState state, int trackIndex)
	{
		HandleAnimationEnd();
	}

	private void OnAnimationEnd(Spine.AnimationState state, int trackIndex)
	{
		HandleAnimationEnd();
	}

	private void HandleAnimationEnd()
	{
		if (icon != null)
		{
			rewardParticleSystem.transform.position = icon.transform.position;
			rewardParticleSystem.Play();
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.bonusBoxCollected);
			ParticleSystem.MainModule main = rewardParticleSystem.main;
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

	private void OnAnimationEvent(Spine.AnimationState state, int trackIndex, Spine.Event e)
	{
		HandleAnimationEvent(e.Data.Name);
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
						confetti2ParticleSystem.Play();
					}
				}
				else
				{
					confetti1ParticleSystem.Play();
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
		horns.gameObject.SetActive(show);
		if (!show)
		{
			return;
		}
		StartCoroutine(ShowHorns());
	}

	private IEnumerator ShowHorns()
	{
		for (int i = 0; i < hornRenderers.Length; i++)
		{
			hornRenderers[i].enabled = false;
		}
		foreach (SpineCompactPlayback horn in hornAnimations)
		{
			horn.State.ClearTracks();
			horn.State.AddAnimation(0, hornAnimation, false, 0f);
		}
		foreach (SkeletonAnimation horn in legacyHornAnimations)
		{
			horn.state.ClearTracks();
			horn.state.AddAnimation(0, hornAnimation, false, 0f);
		}
		yield return null;
		for (int k = 0; k < hornRenderers.Length; k++)
		{
			hornRenderers[k].enabled = true;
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

	[SerializeField]
	private float showTime;

	[SerializeField]
	private Transform targetPosition;

	[SerializeField]
	private string hornAnimation;

	[SerializeField]
	private string rewardAnimationName;

	[SerializeField]
	private GameObject rewardParticles;

	[SerializeField]
	private GameObject confettiParticles;

	[SerializeField]
	private SpineCompactPlayback rewardAnimation;

	[SerializeField]
	private GameObject epicRewardBackground;

	[SerializeField]
	private GameObject rareRewardBackground;

	[SerializeField]
	private GameObject commonRewardBackground;

	[SerializeField]
	private GameObject regularRewardBackground;

	private Transform horns;

	private GameObject icon;

	private SpineCompactPlayback[] hornAnimations = Array.Empty<SpineCompactPlayback>();

	private SkeletonAnimation[] legacyHornAnimations = Array.Empty<SkeletonAnimation>();

	private Renderer[] hornRenderers;

	private ParticleSystem rewardParticleSystem;

	private ParticleSystem confetti1ParticleSystem;

	private ParticleSystem confetti2ParticleSystem;

	private Dictionary<BackgroundType, GameObject> backgroundDictionary;

	private Action onClosed;

	public enum BackgroundType
	{
		Epic,
		Rare,
		Common,
		Regular
	}
}
