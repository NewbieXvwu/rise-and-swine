using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>The engine: it powers the parts connected to it, and only counts as placed correctly inside a frame.</summary>
	public class Engine : BasePart
	{
		public override bool CanBeEnabled()
		{
			return true;
		}

		public override bool HasOnOffToggle()
		{
			return true;
		}

		public override bool IsEnabled()
		{
			return m_running;
		}

		public override bool IsIntegralPart()
		{
			return true;
		}

		public override bool CanBeEnclosed()
		{
			return true;
		}

		public override bool ValidatePart()
		{
			return m_enclosedInto != null;
		}

		public override void Initialize()
		{
			contraption.m_enginesAmount++;
			m_visualizationPart = transform.GetChild(0);
			m_restVisualPosition = m_visualizationPart.localPosition;
		}

		public override void OnDetach()
		{
			m_engineBroken = true;
			if (m_running)
			{
				SetEnabled(false);
			}
			contraption.m_enginesAmount--;
			m_audioManager.RemoveCombinedLoopingEffect(m_engineSound, m_loopingSound);
			base.OnDetach();
		}

		private void Start()
		{
			m_audioManager = Singleton<AudioManager>.Instance;
			ResourceId partId = Id;
			if (partId != PartIds.EngineSmall)
			{
				if (partId != PartIds.Engine)
				{
					if (partId == PartIds.EngineBig)
					{
						m_engineSound = WPFMonoBehaviour.gameData.commonAudioCollection.V8Engine;
					}
				}
				else
				{
					m_engineSound = WPFMonoBehaviour.gameData.commonAudioCollection.engine;
				}
			}
			else if (HasTag("Alien"))
			{
				m_engineSound = WPFMonoBehaviour.gameData.commonAudioCollection.alienEngineLoop;
			}
			else
			{
				m_engineSound = WPFMonoBehaviour.gameData.commonAudioCollection.electricEngine;
			}
		}

		private void Update()
		{
			if (m_running && !m_loopingSound)
			{
				m_loopingSound = m_audioManager.SpawnCombinedLoopingEffect(m_engineSound, gameObject.transform);
				const float engineLoopBasePitch = 0.8f;
				const float pitchGainPerEngine = 0.1f;
				m_loopingSound.GetComponent<AudioSource>().pitch = Mathf.Clamp(engineLoopBasePitch + pitchGainPerEngine * (float)contraption.m_enginesAmount, 0f, 1f);
			}
			else if (!m_running && m_loopingSound)
			{
				m_audioManager.RemoveCombinedLoopingEffect(m_engineSound, m_loopingSound);
				m_loopingSound = null;
			}
			if (m_running)
			{
				JitterEngineVisual();
			}
		}

		private void JitterEngineVisual()
		{
			if (Time.deltaTime > 0f)
			{
				const float engineVibrationRadius = 0.1f;
				m_visualizationPart.localPosition = m_restVisualPosition + (Vector3)UnityEngine.Random.insideUnitCircle * engineVibrationRadius;
			}
		}

		protected override void OnTouch()
		{
			if (contraption.ActivateAllPoweredParts(ConnectedComponent) == 0)
			{
				SetEnabled(!m_running);
			}
		}

		public override void SetEnabled(bool enabled)
		{
			m_running = (enabled && !m_engineBroken);
			if (smokeEmitter != null)
			{
				if (m_running)
				{
					smokeEmitter.Play();
				}
				else
				{
					smokeEmitter.Stop();
				}
			}
			if (flameEmitter != null)
			{
				if (m_running)
				{
					flameEmitter.Play();
				}
				else
				{
					flameEmitter.Stop();
				}
			}
		}

		public bool m_running;

		private Transform m_visualizationPart;

		private Vector3 m_restVisualPosition;

		private bool m_engineBroken;

		private GameObject m_loopingSound;

		private AudioSource m_engineSound;

		private AudioManager m_audioManager;

		public ParticleSystem smokeEmitter;

		public ParticleSystem flameEmitter;
	}
}
