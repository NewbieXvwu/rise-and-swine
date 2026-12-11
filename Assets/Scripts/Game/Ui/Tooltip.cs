using System.Collections;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Modding;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class Tooltip : MonoBehaviour
	{
		// A tooltip starts tiny and grows in its opening animation.
		private const float HiddenScale = 0.001f;

		// The arrow moves this far to stay inside the screen.
		private const float ArrowShift = 7f;

		// Kanji is wider than Latin text, so it wraps sooner.
		private const int KanjiWrapLength = 13;
		private const int LatinWrapLength = 24;

		private void Awake()
		{
			arrow = transform.Find("Arrow");
			if (arrow != null)
			{
				arrowOriginalPosition = arrow.localPosition;
			}
			background = transform.Find("Popup");
			if (background != null)
			{
				backgroundOriginalPosition = background.localPosition;
				Transform infoTransform = background.Find("InfoText");
				if (infoTransform != null)
				{
					locale = infoTransform.GetComponent<TextMeshLocale>();
					infoText = infoTransform.GetComponent<TextMeshPro>();
				}
				else
				{
					Debug.LogError("Tooltip: no Popup/InfoText child", this);
				}
			}
			transform.localScale = Vector3.one * HiddenScale;
			hudCamera = Singleton<GuiManager>.Instance.FindCamera();
			m_playback = GetComponent<AnimationPlayback>();
		}

		private IEnumerator Start()
		{
			yield return null;
			if (string.IsNullOrEmpty(thisLocaleKey))
			{
				yield break;
			}
			SetText(thisLocaleKey);
			Play("TooltipOpen");
			yield break;
		}

		private void Update()
		{
			if (!closing && GuiManager.GetPointer().dragging)
			{
				Close();
			}
			if (followTarget)
			{
				if (hudCamera && background && !IsPlaying())
				{
					Vector3 cameraRight = Vector3.right * ((float)Screen.width / (float)Screen.height) * hudCamera.orthographicSize;
					Vector3 backgroundEdge = Vector3.right * (transform.position.x + background.GetComponent<Renderer>().bounds.size.x) + Vector3.up * (transform.position.y + background.GetComponent<Renderer>().bounds.size.y);
					if (cameraRight.x < backgroundEdge.x)
					{
						Vector3 screenOffset = Vector3.right * (cameraRight.x - backgroundEdge.x);
						background.localPosition = backgroundOriginalPosition + screenOffset;
						if (arrow && screenOffset.x < -ArrowShift)
						{
							arrow.localPosition = arrowOriginalPosition + (screenOffset + Vector3.right * ArrowShift);
						}
					}
				}
				transform.position = followTarget.position;
			}
		}

		private void Close()
		{
			closing = true;
			Play("TooltipClose");
			StartCoroutine(DelayClose());
		}

		private IEnumerator DelayClose()
		{
			while (IsPlaying())
			{
				yield return null;
			}
			Destroy(gameObject);
			yield break;
		}

		private void Play(string clip)
		{
			if (!m_playback || !m_playback.Play(clip))
			{
				Debug.LogError($"Tooltip could not play '{clip}'.", this);
			}
		}

		private bool IsPlaying()
		{
			return m_playback && m_playback.IsPlaying;
		}

		private void SetText(string localeKey)
		{
			thisLocaleKey = localeKey;
			infoText.text = thisLocaleKey;
			locale.RefreshTranslation(null);
			if (TextMeshHelper.UsesKanjiCharacters())
			{
				TextMeshHelper.Wrap(infoText, KanjiWrapLength, false);
			}
			else
			{
				TextMeshHelper.Wrap(infoText, LatinWrapLength, false);
			}
		}

		public void SetLocaleKey(string tooltipLocaleKey)
		{
			thisLocaleKey = tooltipLocaleKey;
		}

		public void SetTarget(Transform newTarget)
		{
			followTarget = newTarget;
		}

		private TextMeshLocale locale;

		private TextMeshPro infoText;

		private bool closing;

		private AnimationPlayback m_playback;

		private string thisLocaleKey = string.Empty;

		private Transform followTarget;

		private Camera hudCamera;

		private Transform background;

		private Transform arrow;

		private Vector3 backgroundOriginalPosition;

		private Vector3 arrowOriginalPosition;
	}
}
