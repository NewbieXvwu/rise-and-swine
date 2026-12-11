using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>A pressure plate: a part on it sends PressureButtonPressed with its id, and leaving it sends PressureButtonReleased after a delay.</summary>
	public class PressureButton : WPFMonoBehaviour, IDataLoadedReceiver
	{
		private const float ReleaseDelay = 0.1f;

		public void OnDataLoaded()
		{
			if (!m_button)
			{
				m_button = transform.Find("Button").gameObject;
			}
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
			StopAllCoroutines();
		}

		public void OnTriggerEnter(Collider other)
		{
			if (m_oneTimer && m_isPressed)
			{
				return;
			}
			if (other.gameObject.layer == LayerMask.NameToLayer("Contraption") || other.gameObject.tag == "Dynamic")
			{
				StopAllCoroutines();
				Pressed();
			}
		}

		public void OnTriggerStay(Collider other)
		{
			if (m_oneTimer && m_isPressed)
			{
				return;
			}
			if ((other.gameObject.layer == LayerMask.NameToLayer("Contraption") || other.gameObject.tag == "Dynamic") && !m_isPressed)
			{
				Pressed();
			}
		}

		public void OnTriggerExit(Collider other)
		{
			if ((!m_oneTimer && other.gameObject.layer == LayerMask.NameToLayer("Contraption")) || other.gameObject.tag == "Dynamic")
			{
				StartCoroutine(ReleaseDelayed(ReleaseDelay));
			}
		}

		private IEnumerator ReleaseDelayed(float delay)
		{
			m_isPressed = false;
			if (m_timer > 0f)
			{
				delay = m_timer;
			}
			yield return new WaitForSeconds(delay);
			if (!m_isPressed)
			{
				Released();
			}
			yield break;
		}

		private void Released()
		{
			if (!m_isPressed)
			{
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.pressureButtonRelease, transform);
			}
			if (m_button)
			{
				m_button.SetActive(true);
			}
			EventManager.Send(new PressureButtonReleased(m_pressureID));
			m_isPressed = false;
		}

		private void Pressed()
		{
			if (!m_isPressed)
			{
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.pressureButtonClick, transform);
			}
			m_isPressed = true;
			if (m_button)
			{
				m_button.SetActive(false);
			}
			EventManager.Send(new PressureButtonPressed(m_pressureID));
		}

		private void OnGameStateChanged(GameStateChanged newState)
		{
			if ((newState.state == LevelManager.GameState.Running && lastTrackedState == LevelManager.GameState.Building) || ((newState.state == LevelManager.GameState.Building || newState.state == LevelManager.GameState.ShowingUnlockedParts) && (lastTrackedState == LevelManager.GameState.Running || lastTrackedState == LevelManager.GameState.PausedWhileRunning)))
			{
				Released();
			}
			lastTrackedState = newState.state;
		}

		[SerializeField]
		private int m_pressureID;

		[SerializeField]
		private float m_timer;

		[SerializeField]
		private bool m_oneTimer;

		[SerializeField]
		private GameObject m_button;

		private bool m_isPressed;

		private LevelManager.GameState lastTrackedState;
	}
}
