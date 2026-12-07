using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Parts;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class GadgetButton : Button
	{
		public bool Enabled
		{
			get
			{
				return m_enabled;
			}
			set
			{
				colliders = GetComponentsInChildren<Collider>();
				renderers = GetComponentsInChildren<Renderer>();
				for (int colliderIndex = 0; colliderIndex < colliders.Length; colliderIndex++)
				{
					colliders[colliderIndex].enabled = value;
				}
				for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
				{
					renderers[rendererIndex].enabled = value;
				}
				m_enabled = value;
			}
		}

		public VisibilityCondition VisibilityCondition
		{
			get
			{
				return visibilityCondition;
			}
		}

		public override bool AllowMultitouch()
		{
			return true;
		}

		public float PlacementOrder
		{
			get
			{
				return m_placementOrder;
			}
			set
			{
				m_placementOrder = value;
				m_stateUpdateTimer = 0.01f * m_placementOrder;
			}
		}

		protected override void ButtonAwake()
		{
			m_spriteAnimation = gameObject.AddComponent<SpriteAnimation>();
			m_spriteAnimation.CopyFrom(m_buttonAnimationPrefab);
			if (soundEffect == null)
			{
				soundEffect = Singleton<GameManager>.Instance.gameData.commonAudioCollection.gadgetButtonClick;
			}
			levelManager = WPFMonoBehaviour.levelManager;
			colliders = GetComponentsInChildren<Collider>();
			renderers = GetComponentsInChildren<Renderer>();
			visibilityCondition = GetComponent<VisibilityCondition>();
		}

		protected override void OnActivate()
		{
			base.OnActivate();
			EventManager.Send(new GadgetControlEvent(LegacyPartIds.ToId(m_partType), m_direction));
		}

		private void OnEnable()
		{
			m_gadgetSprite = transform.Find("Gadget").gameObject;
			UpdateState();
		}

		protected override void ButtonUpdate()
		{
			m_stateUpdateTimer += Time.deltaTime;
			if (m_stateUpdateTimer >= 0.2f)
			{
				UpdateState();
				m_stateUpdateTimer = 0f;
			}
			if (m_partsEnabled)
			{
				m_enabledTimer += Time.deltaTime;
				if (m_partType == BasePart.PartType.Bellows)
				{
					Vector3 gadgetScale = m_gadgetSprite.transform.localScale;
					gadgetScale.y = Bellows.CompressionScale(m_enabledTimer);
					m_gadgetSprite.transform.localScale = gadgetScale;
					if (m_enabledTimer > 0.8f + ((!Bellows.HasAlienBellows) ? 0.3f : 0.15f))
					{
						m_enabledTimer = 0f;
					}
				}
				else
				{
					m_gadgetSprite.transform.localPosition = (Vector3)UnityEngine.Random.insideUnitCircle * 0.075f + new Vector3(0f, 0f, -0.1f);
				}
			}
		}

		public void UpdateState()
		{
			if (m_partType != BasePart.PartType.Engine)
			{
				UpdateGadgetState();
			}
			else if (levelManager && levelManager.ContraptionRunning)
			{
				bool allPartsEnabled = levelManager.ContraptionRunning.AllPoweredPartsEnabled();
				if (allPartsEnabled)
				{
					m_spriteAnimation.Play("On");
				}
				else
				{
					m_spriteAnimation.Play("Off");
				}
				m_partsEnabled = allPartsEnabled;
			}
		}

		private void UpdateGadgetState()
		{
			if (!levelManager || !levelManager.ContraptionRunning)
			{
				return;
			}
			bool partsEnabled = (m_partTier != BasePart.PartTier.Regular) ? levelManager.ContraptionRunning.AnyPartsEnabled(LegacyPartIds.ToId(m_partType), m_partTier, m_direction) : levelManager.ContraptionRunning.AnyPartsEnabled(LegacyPartIds.ToId(m_partType), m_direction);
			if (!partsEnabled && m_partsEnabled)
			{
				m_gadgetSprite.transform.localPosition = new Vector3(0f, 0f, -0.1f);
				m_gadgetSprite.transform.localScale = Vector3.one;
				m_enabledTimer = 0f;
			}
			if (partsEnabled != m_partsEnabled)
			{
				if (partsEnabled)
				{
					m_spriteAnimation.Play("On");
				}
				else
				{
					m_spriteAnimation.Play("Off");
				}
			}
			m_partsEnabled = partsEnabled;
			if (m_partType != BasePart.PartType.Engine)
			{
				if (!levelManager.ShowOnlyEngineButton)
				{
					Enabled = levelManager.ContraptionRunning.HasActiveParts(LegacyPartIds.ToId(m_partType), m_direction);
				}
				else
				{
					Enabled = false;
				}
			}
		}

		public BasePart.PartType m_partType;

		public BasePart.Direction m_direction;

		public BasePart.PartTier m_partTier;

		public SpriteAnimation m_buttonAnimationPrefab;

		private float m_placementOrder;

		private LevelManager levelManager;

		private GameObject m_gadgetSprite;

		private float m_stateUpdateTimer;

		private bool m_partsEnabled;

		private bool m_enabled;

		private float m_enabledTimer;

		private SpriteAnimation m_spriteAnimation;

		private Collider[] colliders;

		private Renderer[] renderers;

		private VisibilityCondition visibilityCondition;
	}
}
