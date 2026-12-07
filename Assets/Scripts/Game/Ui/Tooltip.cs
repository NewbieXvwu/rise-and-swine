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
				Transform transform = background.Find("InfoText");
				if (transform != null)
				{
					locale = transform.GetComponent<TextMeshLocale>();
					infoText = transform.GetComponent<TextMeshPro>();
				}
			}
			transform.localScale = Vector3.one * 0.001f;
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
					Vector3 vector = Vector3.right * ((float)Screen.width / (float)Screen.height) * hudCamera.orthographicSize;
					Vector3 vector2 = Vector3.right * (transform.position.x + background.GetComponent<Renderer>().bounds.size.x) + Vector3.up * (transform.position.y + background.GetComponent<Renderer>().bounds.size.y);
					if (vector.x < vector2.x)
					{
						Vector3 vector3 = Vector3.right * (vector.x - vector2.x);
						background.localPosition = backgroundOriginalPosition + vector3;
						if (arrow && vector3.x < -7f)
						{
							arrow.localPosition = arrowOriginalPosition + (vector3 + Vector3.right * 7f);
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
				TextMeshHelper.Wrap(infoText, 13, false);
			}
			else
			{
				TextMeshHelper.Wrap(infoText, 24, false);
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
