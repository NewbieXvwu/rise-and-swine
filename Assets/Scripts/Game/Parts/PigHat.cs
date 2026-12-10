using System;
using System.Collections;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>Puts a random hat from its list on a pig. The pick draws from the global UnityEngine.Random, so it is part of the sequence the physics shares.</summary>
	public class PigHat : MonoBehaviour
	{
		// The hat is destroyed after its fly-away animation.
		private const float FlyAwaySeconds = 1.2f;

		private void Start()
		{
			m_transform = transform;
			if (m_transform.childCount > 0)
			{
				m_hat = m_transform.GetChild(0).gameObject;
			}
			if (m_hat == null && m_hats.Length > 0 && Singleton<GameManager>.IsInstantiated() && Singleton<GameManager>.Instance.GetGameState() == GameManager.GameState.Level && Singleton<GameManager>.Instance.CurrentEpisodeLabel.Equals("6"))
			{
				int hatIndex = UnityEngine.Random.Range(0, m_hats.Length);
				m_hat = Instantiate<GameObject>(m_hats[hatIndex], m_transform.position, m_transform.rotation);
				m_hat.transform.parent = m_transform;
				m_hat.transform.localPosition = m_hats[hatIndex].transform.position;
				m_state = new PigHat.State?(PigHat.State.Inactive);
			}
			if ((Singleton<GameManager>.IsInstantiated() && !Singleton<GameManager>.Instance.CurrentEpisodeLabel.Equals("6")) || m_hats.Length <= 0)
			{
				Destroy(gameObject);
			}
		}

		private void Update()
		{
			State? state = m_state;
			if (state == null)
			{
				return;
			}
			State? state2 = m_state;
			if (state2 != null)
			{
				State value = state2.Value;
				if (value != PigHat.State.Inactive)
				{
					if (value != PigHat.State.Moving)
					{
						if (value == PigHat.State.Detaching)
						{
							Detaching();
						}
					}
					else
					{
						Moving();
					}
				}
				else
				{
					Inactive();
				}
			}
		}

		private void Inactive()
		{
			if (WPFMonoBehaviour.levelManager == null || WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.Running || WPFMonoBehaviour.levelManager.TimeElapsed <= 0f)
			{
				return;
			}
			m_lastPos = m_transform.position;
			m_lastTime = Time.time;
			m_state = new PigHat.State?(PigHat.State.Moving);
		}

		private void Moving()
		{
			float time = Time.time;
			float elapsed = time - m_lastTime;
			float speed = Vector3.Distance(m_transform.position, m_lastPos) / elapsed;
			if (speed > m_speedThreshold)
			{
				m_state = new PigHat.State?(PigHat.State.Detaching);
			}
			else
			{
				m_lastPos = m_transform.position;
				m_lastTime = time;
			}
		}

		private void Detaching()
		{
			Transform transform = m_hat.transform.Find("Visualization");
			Quaternion rotation = transform.rotation;
			m_transform.parent = null;
			m_transform.localRotation = Quaternion.identity;
			transform.rotation = rotation;
			AnimationPlayback playback = m_hat.GetComponent<AnimationPlayback>();
			if (playback)
			{
				playback.Play();
			}
			m_state = null;
			StartCoroutine(DelayedAction(delegate
			{
				Destroy(gameObject);
			}, FlyAwaySeconds));
		}

		public void Show(bool show)
		{
			if (m_hat == null)
			{
				return;
			}
			Renderer[] componentsInChildren = m_hat.GetComponentsInChildren<Renderer>(true);
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				componentsInChildren[i].enabled = show;
			}
		}

		private IEnumerator DelayedAction(Action action, float delay)
		{
			yield return new WaitForSeconds(delay);
			action();
			yield break;
		}

		[SerializeField]
		private float m_speedThreshold = 1f;

		[SerializeField]
		private GameObject[] m_hats;

		private State? m_state = new PigHat.State?(PigHat.State.Inactive);

		private Vector3 m_lastPos;

		private float m_lastTime;

		private Transform m_transform;

		private GameObject m_hat;

		private enum State
		{
			Inactive,
			Moving,
			Detaching
		}
	}
}
