using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>A goal the contraption collects by reaching it, such as the box of a box challenge; it can be disabled and its children hidden.</summary>
	public class Collectable : Goal, IDataLoadedReceiver
	{
		public void OnDataLoaded()
		{
			originalPosition = transform.position;
			m_renderer = GetComponent<Renderer>();
			m_childRenderers = GetComponentsOnlyInChildren<Renderer>();
			m_collider = GetComponent<Collider>();
			m_childColliders = GetComponentsOnlyInChildren<Collider>();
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

		protected void DisableGoal(bool disable)
		{
			if (m_renderer != null)
			{
				m_renderer.enabled = !disable;
			}
			if (m_collider != null)
			{
				m_collider.enabled = !disable;
			}
			disabled = disable;
			HideChildren(disable);
			Rigidbody component = GetComponent<Rigidbody>();
			if (component)
			{
				component.isKinematic = disable;
			}
		}

		protected void HideChildren(bool hide)
		{
			for (int i = 0; i < m_childRenderers.Length; i++)
			{
				m_childRenderers[i].enabled = !hide;
			}
			for (int j = 0; j < m_childColliders.Length; j++)
			{
				m_childColliders[j].enabled = !hide;
			}
		}

		protected override void OnGoalEnter(BasePart part)
		{
			if (collected || WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Completed)
			{
				return;
			}
			if (collectedEffect)
			{
				Instantiate<ParticleSystem>(collectedEffect, transform.position, collectedEffect.transform.rotation);
			}
			AudioManager instance = Singleton<AudioManager>.Instance;
			instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.bonusBoxCollected, transform.position);
			collected = true;
			EventManager.Send(default(ObjectiveAchieved));
			DisableGoal(true);
		}

		protected override void OnReset()
		{
			collected = false;
			transform.position = originalPosition;
			DisableGoal(false);
		}

		[SerializeField]
		protected ParticleSystem collectedEffect;

		public bool collected;

		protected bool disabled;

		private Vector3 originalPosition;

		private Renderer m_renderer;

		private Renderer[] m_childRenderers;

		private Collider m_collider;

		private Collider[] m_childColliders;
	}
}
