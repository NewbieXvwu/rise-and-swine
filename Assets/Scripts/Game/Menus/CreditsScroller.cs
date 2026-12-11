using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Online;
using RiseAndSwine.Rewards;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class CreditsScroller : MonoBehaviour
	{
		// Vertical gap between two credits clusters.
		private const float ClusterGap = 2f;

		// Height at which the credits start, and where they wrap back to.
		private const float ScrollStartY = 25f;

		// Extra scroll past the lowest credit line before the credits wrap.
		private const float WrapMargin = 12f;

		// Distance one notch of the mouse wheel scrolls.
		private const float MouseWheelScrollDistance = 10f;

		// After a drag the credits coast: below this speed they stop, and the
		// velocity keeps this fraction of itself per 60 Hz frame.
		private const float MinimumCoastSpeed = 0.01f;

		private const float CoastDampingPerFrame = 0.925f;

		private const float ReferenceFrameSeconds = 0.0166666675f;

		// Speed of the automatic scroll.
		private const float AutoScrollSpeed = 1.5f;

		// Seconds of drag history used to measure the release velocity.
		private const float ScrollHistorySeconds = 0.1f;

		public void InstantiateCredits()
		{
			float y = 0f;
			List<CreditsCluster> list = new List<CreditsCluster>(GetComponentsInChildren<CreditsCluster>());
			list.Sort((CreditsCluster c1, CreditsCluster c2) => c1.gameObject.name.CompareTo(c2.gameObject.name));
			foreach (CreditsCluster creditsCluster in list.ToArray())
			{
				y = creditsCluster.CreateCreditsCluster(new Vector3(0f, y, 0f)) + -ClusterGap;
			}
		}

		public void CleanCredits()
		{
			foreach (CreditsCluster creditsCluster in GetComponentsInChildren<CreditsCluster>())
			{
				TMP_Text[] texts = creditsCluster.GetComponentsInChildren<TMP_Text>();
				foreach (TMP_Text textMesh in texts)
				{
					DestroyImmediate(textMesh.gameObject);
				}
			}
		}

		private void Start()
		{
			if (m_disableScrolling)
			{
				return;
			}
			transform.position = new Vector3(transform.position.x, ScrollStartY, transform.position.z);
			m_position = transform.position;
			Transform[] componentsInChildren = GetComponentsInChildren<Transform>();
			foreach (Transform transform in componentsInChildren)
			{
				if (-transform.localPosition.y > wrapLimitUp)
				{
					wrapLimitUp = -transform.localPosition.y;
				}
			}
			wrapLimitUp += WrapMargin;
		}

		private void Awake()
		{
			PlayLoop(GameObject.Find("PigJumping"), "PigLevelCompleteAnimation");
			PlayLoop(GameObject.Find("Pig_Shadow"), "LevelCompleteShadowAnimation");
			string text = string.Format("Version {0} - {1}", Singleton<BuildCustomizationLoader>.Instance.ApplicationVersion, Singleton<BuildCustomizationLoader>.Instance.SVNRevisionNumber);
			GameObject.Find("VersionID").GetComponent<TMP_Text>().text = text;
			GameObject.Find("VersionIDShadow").GetComponent<TMP_Text>().text = text;
		}

		private void OnEnable()
		{
			if (m_disableScrolling)
			{
				return;
			}
			m_scrolling = true;
			transform.position = (m_position = new Vector3(m_position.x, ScrollStartY, m_position.z));
		}

		private void OnDisable()
		{
			if (m_disableScrolling)
			{
				return;
			}
			transform.position = new Vector3(transform.position.x, wrapLimitUp, transform.position.z);
			m_position = transform.position;
		}

		private void Update()
		{
			if (m_disableScrolling)
			{
				return;
			}
			Camera component = GameObject.FindGameObjectWithTag("HUDCamera").GetComponent<Camera>();
			GuiManager.Pointer pointer = GuiManager.GetPointer();
			if (pointer.up)
			{
				m_scrolling = true;
			}
			if (pointer.down)
			{
				m_scrolling = false;
				m_dragStartPosition = component.ScreenToWorldPoint(pointer.position);
			}
			else if (pointer.dragging && !LootCrateOpenDialog.DialogOpen)
			{
				Vector3 pointerPosition = component.ScreenToWorldPoint(pointer.position);
				Vector3 newDelta = pointerPosition - m_dragStartPosition;
				CalculateScrollVelocity(newDelta);
				m_dragStartPosition = pointerPosition;
				m_position.y = m_position.y + newDelta.y;
			}
			else if (InputManager.MouseWheelAxis != 0f)
			{
				m_position.y = m_position.y + -MouseWheelScrollDistance * InputManager.MouseWheelAxis;
			}
			else if (m_scrollVelocity.magnitude > MinimumCoastSpeed)
			{
				Vector3 coastDelta = Time.deltaTime * m_scrollVelocity;
				m_scrollVelocity *= FloatMath.Pow(CoastDampingPerFrame, Time.deltaTime / ReferenceFrameSeconds);
				m_position.y = m_position.y + coastDelta.y;
			}
			if (m_scrolling || LootCrateOpenDialog.DialogOpen)
			{
				m_position.y = m_position.y + AutoScrollSpeed * Time.deltaTime;
			}
			if (m_position.y < ScrollStartY)
			{
				m_position = new Vector3(m_position.x, wrapLimitUp, m_position.z);
			}
			else if (m_position.y > wrapLimitUp)
			{
				m_position = new Vector3(m_position.x, ScrollStartY, m_position.z);
			}
			transform.position = m_position;
		}

		private void CalculateScrollVelocity(Vector3 newDelta)
		{
			while (m_scrollHistory.Count > 0 && m_scrollHistory.Peek().time < Time.time - ScrollHistorySeconds)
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

		public void LaunchEula()
		{
			URLManager.Instance.OpenURL(URLManager.LinkType.Eula);
		}

		public void LaunchPrivacyPolicy()
		{
			URLManager.Instance.OpenURL(URLManager.LinkType.Privacy);
		}

		public bool m_disableScrolling;

		private bool m_scrolling;

		private Vector3 m_dragStartPosition;

		private Queue<ScrollData> m_scrollHistory = new Queue<ScrollData>();

		private Vector3 m_scrollVelocity;

		private Vector3 m_position;

		private float wrapLimitUp = -1f;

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

		private static void PlayLoop(GameObject target, string clip)
		{
			AnimationPlayback playback = target ? target.GetComponent<AnimationPlayback>() : null;
			if (playback)
			{
				playback.WrapMode = PlaybackWrapMode.Loop;
				playback.Play(clip);
				return;
			}
			Debug.LogError($"CreditsScroller cannot loop '{clip}': {PathOf(target)} has no AnimationPlayback.", target);
		}

		private static string PathOf(GameObject target)
		{
			if (!target)
			{
				return "<missing>";
			}
			string path = target.name;
			for (Transform parent = target.transform.parent; parent; parent = parent.parent)
			{
				path = parent.name + "/" + path;
			}
			return path;
		}

	}
}
