using System;
using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class AlienCraftingMachineConverter : WPFMonoBehaviour
	{
		public bool RoutineShown
		{
			get
			{
				return GameProgress.GetBool(ProgressKeys.AlienCraftingMachineShown, false, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetBool(ProgressKeys.AlienCraftingMachineShown, value, GameProgress.Location.Local);
			}
		}

		public bool ShowingRoutine
		{
			get
			{
				return m_showingRoutine;
			}
		}

		public bool IsAlienMachine
		{
			get
			{
				return customizationsCheck.AllCommon && customizationsCheck.AllRare && customizationsCheck.AllEpic;
			}
		}

		private void Awake()
		{
			m_curtainRenderers = m_curtainAnimation.gameObject.GetComponentsInChildren<Renderer>();
			for (int i = 0; i < m_curtainRenderers.Length; i++)
			{
				m_curtainRenderers[i].enabled = false;
			}
		}

		private void Start()
		{
			if (IsAlienMachine && !RoutineShown)
			{
				EventManager.Connect(this, new EventManager.OnEvent<WorkshopMenu.CraftingMachineEvent>(OnCraftingMachineEvent));
			}
			EventManager.Connect(this, new EventManager.OnEvent<UIEvent>(OnUIEvenet));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<WorkshopMenu.CraftingMachineEvent>(OnCraftingMachineEvent));
			EventManager.Disconnect(new EventManager.OnEvent<UIEvent>(OnUIEvenet));
		}

		[ContextMenu("Upgrade to alien machine")]
		private void ContextMenuShow()
		{
			StartCoroutine(Show());
		}

		private void OnCraftingMachineEvent(WorkshopMenu.CraftingMachineEvent data)
		{
			WorkshopMenu.CraftingMachineAction action = data.action;
			if (action == WorkshopMenu.CraftingMachineAction.Idle)
			{
				EventManager.Disconnect(new EventManager.OnEvent<WorkshopMenu.CraftingMachineEvent>(OnCraftingMachineEvent));
				Check();
			}
		}

		private void OnUIEvenet(UIEvent data)
		{
			UIEvent.Type type = data.type;
			if (type == UIEvent.Type.ClosedLootWheel)
			{
				Check();
			}
		}

		public void Check()
		{
			if (IsAlienMachine && !RoutineShown)
			{
				StartCoroutine(Show());
			}
		}

		private IEnumerator Show()
		{
			m_showingRoutine = true;
			if (OnBeginUpgrade != null)
			{
				OnBeginUpgrade();
			}
			m_curtainAnimation.State.End += OnIntroEnd;
			m_curtainAnimation.State.SetAnimation(0, m_curtainIntroAnimationName, false);
			yield return null;
			for (int i = 0; i < m_curtainRenderers.Length; i++)
			{
				m_curtainRenderers[i].enabled = true;
			}
			yield break;
		}

		private void OnIntroEnd(SpineCompactAnimationState state, int trackIndex)
		{
			m_curtainAnimation.State.End -= OnIntroEnd;
			AudioSource craftPart = WPFMonoBehaviour.gameData.commonAudioCollection.craftPart;
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(craftPart);
			dustParticles.Play();
			ConvertToAlien();
			if (OnMachineBehindCurtain != null)
			{
				OnMachineBehindCurtain();
			}
			CoroutineRunner.Instance.DelayAction(delegate
			{
				dustParticles.Stop();
				m_curtainAnimation.State.End += OnOutroEnd;
				m_curtainAnimation.State.SetAnimation(0, m_curtainOutroAnimationName, false);
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.alienMachineReveal);
			}, craftPart.clip.length, false);
		}

		public void ConvertToAlien()
		{
			m_craftingMachineAnimation.InitialSkinName = m_alienSkinName;
			m_craftingMachineAnimation.Initialize(true);
			alienScrapCounter.SetActive(true);
			normalScrapCounter.SetActive(false);
			alienPartSilhouette.SetActive(true);
			for (int i = 0; i < m_collectIndicators.Length; i++)
			{
				m_collectIndicators[i].SetActive(false);
			}
		}

		private void OnOutroEnd(SpineCompactAnimationState state, int trackIndex)
		{
			m_curtainAnimation.State.End -= OnOutroEnd;
			m_isAlienMachine = true;
			RoutineShown = true;
			m_showingRoutine = false;
			if (OnEndUpgrade != null)
			{
				OnEndUpgrade();
			}
		}

		public Action OnBeginUpgrade;

		public Action OnEndUpgrade;

		public Action OnMachineBehindCurtain;

		[SerializeField]
		private SpineCompactPlayback m_curtainAnimation;

		[SerializeField]
		private string m_curtainIntroAnimationName;

		[SerializeField]
		private string m_curtainOutroAnimationName;

		[SerializeField]
		private SpineCompactPlayback m_craftingMachineAnimation;

		[SerializeField]
		private string m_alienSkinName;

		[SerializeField]
		private CustomizationsFullCheck customizationsCheck;

		[SerializeField]
		private GameObject normalScrapCounter;

		[SerializeField]
		private GameObject alienScrapCounter;

		[SerializeField]
		private GameObject alienPartSilhouette;

		[SerializeField]
		private GameObject[] m_collectIndicators;

		[SerializeField]
		private ParticleSystem dustParticles;

		private Renderer[] m_curtainRenderers;

		private bool m_showingRoutine;

		private bool m_isAlienMachine;
	}
}
