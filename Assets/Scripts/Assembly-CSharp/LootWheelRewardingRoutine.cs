using System;
using System.Collections;
using System.Collections.Generic;
using Spine.Unity;
using UnityEngine;

public class LootWheelRewardingRoutine : WPFMonoBehaviour
{
	private void Awake()
	{
		horns = base.transform.Find("Horns");
		hornAnimations = horns.gameObject.GetComponentsInChildren<SkeletonAnimation>();
		hornRenderers = horns.gameObject.GetComponentsInChildren<Renderer>();
		if (hornAnimations[0].state == null)
		{
			hornAnimations[0].Initialize(true);
		}
		hornAnimations[0].state.Event += OnAnimationEvent;
		horns.gameObject.SetActive(false);
		rewardParticleSystem = CreateParticles(rewardParticles, Vector3.zero, base.transform);
		rewardParticleSystem.Stop();
		ParticleSystem.MainModule rewardMain = rewardParticleSystem.main;
		rewardMain.playOnAwake = false;
		confetti1ParticleSystem = CreateParticles(confettiParticles, new Vector3(0.333333343f, 0f), base.transform);
		ParticleSystem.MainModule confetti1Main = confetti1ParticleSystem.main;
		confetti1Main.playOnAwake = false;
		confetti1ParticleSystem.Stop();
		confetti2ParticleSystem = CreateParticles(confettiParticles, new Vector3(0.6666667f, 0f), base.transform);
		ParticleSystem.MainModule confetti2Main = confetti2ParticleSystem.main;
		confetti2Main.playOnAwake = false;
		confetti2ParticleSystem.Stop();
		if (rewardAnimation.state == null)
		{
			rewardAnimation.Initialize(true);
		}
		rewardAnimation.state.Event += OnAnimationEvent;
		bgDictionary = new Dictionary<BackgroundType, GameObject>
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
		GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(prefab);
		LayerHelper.SetSortingLayer(gameObject, "Popup", true);
		LayerHelper.SetLayer(gameObject, base.gameObject.layer, true);
		LayerHelper.SetOrderInLayer(gameObject, 1, true);
		Vector3 position = WPFMonoBehaviour.hudCamera.ViewportToWorldPoint(screenPosition);
		gameObject.transform.position = position;
		gameObject.transform.parent = parent;
		Vector3 localPosition = gameObject.transform.localPosition;
		localPosition.z = 0f;
		gameObject.transform.localPosition = localPosition;
		gameObject.transform.rotation = Quaternion.identity;
		return gameObject.GetComponent<ParticleSystem>();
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
		base.StopAllCoroutines();
		horns.gameObject.SetActive(false);
		if (icon)
		{
			UnityEngine.Object.Destroy(icon);
		}
		if (OnClosed != null)
		{
			OnClosed();
			OnClosed = null;
		}
		for (int i = 0; i < hornAnimations.Length; i++)
		{
			if (hornAnimations[i] && hornAnimations[i].state != null)
			{
				hornAnimations[i].state.ClearTracks();
			}
		}
		if (rewardAnimation != null && rewardAnimation.state != null)
		{
			rewardAnimation.state.End -= OnAnimationEnd;
		}
	}

	public void OnPressed()
	{
		if (!base.gameObject.activeSelf)
		{
			return;
		}
		base.gameObject.SetActive(false);
		BackgroundMask.Show(false, this, string.Empty, null, default(Vector3), false);
		if (OnClosed != null)
		{
			OnClosed();
		}
	}

	public void ShowRewarding(bool showHorns, int rewardAmount, GameObject target, BackgroundType bgType, Action OnEnd)
	{
		base.gameObject.SetActive(true);
		ShowHorns(showHorns);
		BackgroundMask.Show(true, this, "Popup", base.transform, Vector3.forward * 0.1f, false);
		icon = ConstructIcon(target, bgType, rewardAmount);
		icon.transform.parent = targetPosition;
		icon.transform.localPosition = Vector3.zero;
		icon.transform.localRotation = Quaternion.identity;
		icon.transform.localScale = Vector3.one;
		OnClosed = OnEnd;
		ShowAnimation();
	}

	private GameObject ConstructIcon(GameObject target, BackgroundType bgType, int rewardAmount)
	{
		GameObject gameObject = new GameObject();
		gameObject = UnityEngine.Object.Instantiate<GameObject>(bgDictionary[bgType]);
		target.transform.parent = gameObject.transform;
		target.transform.localPosition = Vector3.back * 0.1f;
		target.transform.localRotation = Quaternion.identity;
		target.transform.localScale = Vector3.one;
		if (bgType == LootWheelRewardingRoutine.BackgroundType.Regular)
		{
			Transform transform = gameObject.transform.Find("Label");
			Transform transform2 = gameObject.transform.Find("Text");
			if (rewardAmount > 1)
			{
				TextMesh[] componentsInChildren = transform2.gameObject.GetComponentsInChildren<TextMesh>();
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					componentsInChildren[i].text = rewardAmount.ToString();
				}
			}
			else
			{
				transform.gameObject.SetActive(false);
				transform2.gameObject.SetActive(false);
			}
		}
		return gameObject;
	}

	private void ShowAnimation()
	{
		rewardAnimation.state.ClearTracks();
		Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.lootWheelPrizeFly);
		rewardAnimation.state.AddAnimation(0, rewardAnimationName, false, 0f);
		rewardAnimation.state.End += OnAnimationEnd;
	}

	private void OnAnimationEnd(Spine.AnimationState state, int trackIndex)
	{
		if (icon != null)
		{
			rewardParticleSystem.transform.position = icon.transform.position;
			rewardParticleSystem.Play();
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.bonusBoxCollected);
			ParticleSystem.MainModule main = rewardParticleSystem.main;
			base.StartCoroutine(CoroutineRunner.DelayActionSequence(delegate
			{
				OnPressed();
			}, main.startLifetimeMultiplier + main.duration, false));
		}
	}

	private void OnAnimationEvent(Spine.AnimationState state, int trackIndex, Spine.Event e)
	{
		string name = e.Data.Name;
		if (name != null)
		{
			if (!(name == "ground_hit"))
			{
				if (!(name == "confetti1"))
				{
					if (!(name == "confetti2"))
					{
						if (name == "jump")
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
		base.StartCoroutine(ShowHorns());
	}

	private IEnumerator ShowHorns()
	{
		for (int i = 0; i < hornRenderers.Length; i++)
		{
			hornRenderers[i].enabled = false;
		}
		for (int j = 0; j < hornAnimations.Length; j++)
		{
			hornAnimations[j].state.ClearTracks();
			hornAnimations[j].state.AddAnimation(0, hornAnimation, false, 0f);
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
	private SkeletonAnimation rewardAnimation;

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

	private SkeletonAnimation[] hornAnimations;

	private Renderer[] hornRenderers;

	private ParticleSystem rewardParticleSystem;

	private ParticleSystem confetti1ParticleSystem;

	private ParticleSystem confetti2ParticleSystem;

	private Dictionary<BackgroundType, GameObject> bgDictionary;

	private Action OnClosed;

	public enum BackgroundType
	{
		Epic,
		Rare,
		Common,
		Regular
	}
}
