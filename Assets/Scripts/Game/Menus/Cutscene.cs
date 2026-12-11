using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;
using Sprite = RiseAndSwine.Ui.Sprite;

namespace RiseAndSwine.Menus
{
	public class Cutscene : MonoBehaviour
	{
		public void Awake()
		{
			m_scrolling = true;
			float y = m_comic.GetComponent<UnmanagedSprite>().Size.y;
			m_position = new Vector3(0f, -10f - 0.5f * y + 3f);
			m_continueButtonHeight = m_continueButton.GetComponent<Sprite>().Size.y;
		}

		private void Update()
		{
			float widthScale = (float)Screen.width / (float)Screen.height / 1.33333337f;
			m_comic.transform.localScale = new Vector3(widthScale, widthScale, widthScale);
			float y = m_comic.GetComponent<UnmanagedSprite>().Size.y;
			float maxY = 0.5f * y - 10f + 1.3f * widthScale * m_continueButtonHeight;
			float minY = 10f - 0.5f * y;
			Camera hudCamera = GameObject.FindGameObjectWithTag("HUDCamera").GetComponent<Camera>();
			GuiManager.Pointer pointer = GuiManager.GetPointer();
			if (pointer.up)
			{
				m_scrolling = true;
			}
			if (pointer.down)
			{
				m_scrolling = false;
				m_dragStartPosition = hudCamera.ScreenToWorldPoint(pointer.position);
			}
			else if (pointer.dragging)
			{
				Vector3 pointerPosition = hudCamera.ScreenToWorldPoint(pointer.position);
				Vector3 newDelta = pointerPosition - m_dragStartPosition;
				CalculateScrollVelocity(newDelta);
				m_dragStartPosition = pointerPosition;
				float dragMin = Mathf.Min(minY, m_position.y);
				m_position.y = m_position.y + newDelta.y;
				m_position.y = Mathf.Clamp(m_position.y, dragMin, maxY);
			}
			else if (InputManager.MouseWheelAxis != 0f)
			{
				float wheelMin = Mathf.Min(minY, m_position.y);
				m_position.y = m_position.y + -10f * InputManager.MouseWheelAxis * 2f;
				m_position.y = Mathf.Clamp(m_position.y, wheelMin, maxY);
			}
			else if (m_scrollVelocity.magnitude > 0.01f)
			{
				Vector3 coastDelta = Time.deltaTime * m_scrollVelocity;
				m_scrollVelocity *= FloatMath.Pow(0.925f, Time.deltaTime / 0.0166666675f);
				float coastMin = Mathf.Min(minY, m_position.y);
				m_position.y = m_position.y + coastDelta.y;
				m_position.y = Mathf.Clamp(m_position.y, coastMin, maxY);
			}
			if (m_scrolling)
			{
				m_position.y = m_position.y + 2f * Time.deltaTime;
				m_position.y = Mathf.Min(m_position.y, maxY);
			}
			m_comic.transform.position = m_position;
		}

		public void Continue()
		{
			Type cutsceneType = m_cutsceneType;
			if (cutsceneType != Type.EpisodeStart)
			{
				if (cutsceneType == Type.EpisodeEnd)
				{
					Singleton<GameManager>.Instance.LoadEpisodeSelection(false);
				}
			}
			else if (GameProgress.GetInt(ProgressKeys.CutscenePlayed(Singleton<GameManager>.Instance.CurrentSceneName), 0, GameProgress.Location.Local, null) == 1)
			{
				Singleton<GameManager>.Instance.LoadLevelSelection(Singleton<GameManager>.Instance.CurrentEpisode, false);
			}
			else
			{
				Singleton<GameManager>.Instance.LoadLevel(0);
			}
			GameProgress.SetInt(ProgressKeys.CutscenePlayed(Singleton<GameManager>.Instance.CurrentSceneName), 1, GameProgress.Location.Local);
		}

		private void CalculateScrollVelocity(Vector3 newDelta)
		{
			while (m_scrollHistory.Count > 0 && m_scrollHistory.Peek().time < Time.time - 0.1f)
			{
				m_scrollHistory.Dequeue();
			}
			m_scrollHistory.Enqueue(new ScrollData(Time.time, newDelta));
			Vector3 totalDelta = Vector3.zero;
			float time = m_scrollHistory.Peek().time;
			float historySpan = 0f;
			foreach (ScrollData scrollData in m_scrollHistory)
			{
				totalDelta += scrollData.delta;
				historySpan = scrollData.time - time;
			}
			if (historySpan > 0f)
			{
				totalDelta /= historySpan;
			}
			m_scrollVelocity = totalDelta;
		}

		[SerializeField]
		private Type m_cutsceneType;

		public GameObject m_continueButton;

		public GameObject m_comic;

		public float m_continueButtonDelay;

		private Vector3 m_position;

		private bool m_scrolling;

		private Vector3 m_dragStartPosition;

		private Queue<ScrollData> m_scrollHistory = new Queue<ScrollData>();

		private Vector3 m_scrollVelocity;

		private float m_continueButtonHeight;

		private const float WheelScrollSpeedAdjustment = 2f;

		public enum Type
		{
			EpisodeStart,
			EpisodeEnd
		}

		private class ScrollData
		{
			public ScrollData(float time, Vector3 delta)
			{
				this.time = time;
				this.delta = delta;
			}

			public float time;

			public Vector3 delta;
		}
	}
}
