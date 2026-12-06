using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class GoalBox : Goal
	{
		public GameObject GoalAchivement
		{
			set
			{
				m_goalAchievement = value;
			}
		}

		public bool Collected
		{
			get
			{
				return collected;
			}
		}

		public bool Disabled
		{
			get
			{
				return disabled;
			}
		}

		protected override void Start()
		{
			base.Start();
			m_flagVisualization = m_flagObject.GetComponent<Renderer>().material;
			if (m_goalAchievement)
			{
				origGoalPosition = m_goalAchievement.transform.position;
			}
			m_pls = GetComponent<PointLightSource>();
		}

		private static void PlayAnimation(GameObject target)
		{
			AnimationPlayback playback = target.GetComponent<AnimationPlayback>();
			if (playback)
			{
				playback.Play();
				return;
			}
			Debug.LogError($"GoalBox found no AnimationPlayback on {target.name}.", target);
		}

		protected void Update()
		{
			m_flagVisualization.mainTextureOffset -= Vector2.up * Time.deltaTime * 0.25f;
			if (m_flagVisualization.mainTextureOffset.y < -1f)
			{
				m_flagVisualization.mainTextureOffset = new Vector2(m_flagVisualization.mainTextureOffset.x, m_flagVisualization.mainTextureOffset.y + 1f);
			}
			if (m_goalAchievement)
			{
				m_goalAchievement.transform.position = origGoalPosition + Vector3.up * RiseAndSwine.Core.FloatMath.Sin(Time.time * 3f) * 0.25f;
			}
		}

		protected void DisableGoal()
		{
			disabled = true;
			GetComponent<Collider>().enabled = false;
			if (m_pls != null)
			{
				m_pls.isEnabled = false;
			}
		}

		protected void HideChildren(Transform parent)
		{
			for (int i = 0; i < parent.childCount; i++)
			{
				Transform child = parent.GetChild(i);
				if (child.GetComponent<Renderer>())
				{
					child.GetComponent<Renderer>().enabled = false;
				}
				child.gameObject.SetActive(false);
				HideChildren(child);
			}
		}

		protected override void OnGoalEnter(BasePart part)
		{
			if (collected)
			{
				return;
			}
			WPFMonoBehaviour.levelManager.NotifyGoalReachedByPart(part.m_partType);
			if (WPFMonoBehaviour.levelManager.PlayerHasRequiredObjects())
			{
				PlayAnimation(m_flagObject);
				if (m_goalAchievement)
				{
					PlayAnimation(m_goalAchievement);
				}
				if (m_goalParticles != null)
				{
					m_goalParticles.Stop();
				}
				WPFMonoBehaviour.levelManager.NotifyGoalReached();
				collected = true;
				EventManager.Send(default(ObjectiveAchieved));
				DisableGoal();
			}
		}

		protected override void OnReset()
		{
		}

		protected bool collected;

		protected bool disabled;

		protected Material m_flagVisualization;

		[SerializeField]
		protected GameObject m_flagObject;

		[SerializeField]
		protected GameObject m_goalAchievement;

		[SerializeField]
		protected ParticleSystem m_goalParticles;

		protected Vector3 origGoalPosition;

		protected PointLightSource m_pls;
	}
}
