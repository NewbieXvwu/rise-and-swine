using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Ui
{
	public class SliderToggle : Widget
	{
		// The selected icon is drawn larger; both icons and the slider lerp towards
		// their target at this speed (per second).
		private const float SelectedIconScale = 1.2f;

		private const float ToggleAnimationSpeed = 20f;

		// A toggle sound may restart once this fraction of the clip has played.
		private const float ToggleSoundRestartFraction = 0.3f;

		// Frames to wait after a release before the slider follows the selector again.
		private const int ReleaseFreezeFrames = 4;

		// Screen-to-world scale for dragging, matching the HUD camera size.
		private const float DragWorldScale = 20f;

		private bool IsToggled
		{
			get
			{
				return m_episodeSelector != null && m_episodeSelector.IsRotated;
			}
		}

		private void Awake()
		{
			m_hudCamera = Singleton<GuiManager>.Instance.FindCamera();
			m_slider = transform.Find("Slider");
			m_leftIcon = transform.Find("LeftIcon");
			m_rightIcon = transform.Find("RightIcon");
			if (m_slider == null)
			{
				return;
			}
			m_sliderLeftPosition = m_slider.localPosition;
			m_sliderRightPosition = Vector3.up * m_sliderLeftPosition.y + Vector3.right * Mathf.Abs(m_sliderLeftPosition.x);
		}

		private void Start()
		{
			m_slider.localPosition = ((!IsToggled) ? m_sliderLeftPosition : m_sliderRightPosition);
		}

		private void Update()
		{
			if (m_leftIcon != null)
			{
				m_leftIcon.localScale = Vector3.Lerp(m_leftIcon.localScale, (!IsToggled) ? (Vector3.one * SelectedIconScale) : Vector3.one, Time.deltaTime * ToggleAnimationSpeed);
			}
			if (m_rightIcon != null)
			{
				m_rightIcon.localScale = Vector3.Lerp(m_rightIcon.localScale, (!IsToggled) ? Vector3.one : (Vector3.one * SelectedIconScale), Time.deltaTime * ToggleAnimationSpeed);
			}
			if (m_isDragging)
			{
				if (m_wasToggled != IsToggled && m_toggleSound && Time.realtimeSinceStartup - m_lastToggleSoundTime > m_toggleSound.clip.length * ToggleSoundRestartFraction)
				{
					Singleton<AudioManager>.Instance.Play2dEffect(m_toggleSound);
					m_lastToggleSoundTime = Time.realtimeSinceStartup;
				}
				GuiManager.Pointer pointer = GuiManager.GetPointer();
				if (pointer.widget != this)
				{
					OnInput(new InputEvent(InputEvent.EventType.Release, pointer.position));
				}
				m_wasToggled = IsToggled;
				return;
			}
			m_wasToggled = IsToggled;
			if (m_freezeFrames > 0)
			{
				m_freezeFrames--;
				return;
			}
			m_slider.localPosition = Vector3.Lerp(m_slider.localPosition, (!IsToggled) ? m_sliderLeftPosition : m_sliderRightPosition, Time.deltaTime * ToggleAnimationSpeed);
		}

		protected override void OnInput(InputEvent input)
		{
			if (m_slider == null)
			{
				return;
			}
			if (m_episodeSelector != null && m_episodeSelector.IsRotating)
			{
				return;
			}
			InputEvent.EventType eventType = input.type;
			if (eventType != InputEvent.EventType.Press)
			{
				if (eventType != InputEvent.EventType.Release)
				{
					if (eventType == InputEvent.EventType.Drag)
					{
						OnDrag(input.position);
					}
				}
				else
				{
					OnPress(false, default(Vector3), false);
				}
			}
			else
			{
				OnPress(true, input.position, false);
			}
		}

		private void OnPress(bool pressed, Vector3 position = default(Vector3), bool forceToggle = false)
		{
			if (pressed)
			{
				m_toggleStateAtPress = IsToggled;
				m_pressStartTime = Time.realtimeSinceStartup;
				m_isDragging = true;
				m_lastDragPosition = position;
				if (m_episodeSelector != null)
				{
					m_episodeSelector.PrepareRotation();
				}
			}
			else if (m_isDragging)
			{
				m_isDragging = false;
				Vector3 screenPosition = m_hudCamera.WorldToScreenPoint(transform.position);
				bool toggleReleased = m_toggleStateAtPress == IsToggled && Time.realtimeSinceStartup - m_pressStartTime < m_clickThreshold && ((!m_toggleStateAtPress && m_lastDragPosition.x > screenPosition.x) || (m_toggleStateAtPress && m_lastDragPosition.x < screenPosition.x));
				if (m_toggleSound && toggleReleased)
				{
					Singleton<AudioManager>.Instance.Play2dEffect(m_toggleSound);
				}
				if (toggleReleased || forceToggle)
				{
					m_freezeFrames = ReleaseFreezeFrames;
				}
				if (m_episodeSelector != null)
				{
					m_episodeSelector.ReleaseRotation(toggleReleased || forceToggle);
				}
			}
		}

		private void OnDrag(Vector3 position)
		{
			if (!m_isDragging)
			{
				return;
			}
			m_slider.position += Vector3.right * ((position - m_lastDragPosition) * (DragWorldScale / (float)Screen.height)).x;
			if (m_slider.localPosition.x < m_sliderLeftPosition.x)
			{
				m_slider.localPosition = m_sliderLeftPosition;
			}
			else if (m_slider.localPosition.x > m_sliderRightPosition.x)
			{
				m_slider.localPosition = m_sliderRightPosition;
			}
			m_lastDragPosition = position;
			if (m_episodeSelector != null)
			{
				m_episodeSelector.SetRotation(m_slider.localPosition.x / m_sliderRightPosition.x);
			}
		}

		[FormerlySerializedAs("episodeSelector")]
		[SerializeField]
		private CompactEpisodeSelector m_episodeSelector;

		[FormerlySerializedAs("clickThreshold")]
		[SerializeField]
		private float m_clickThreshold = 1f;

		[SerializeField]
		private AudioSource m_toggleSound;

		private Camera m_hudCamera;

		private Transform m_leftIcon;

		private Transform m_rightIcon;

		private Transform m_slider;

		private bool m_isDragging;

		private Vector3 m_lastDragPosition = Vector3.zero;

		private Vector3 m_sliderLeftPosition = Vector3.zero;

		private Vector3 m_sliderRightPosition = Vector3.zero;

		private float m_pressStartTime;

		private bool m_toggleStateAtPress;

		private int m_freezeFrames;

		private bool m_wasToggled;

		private float m_lastToggleSoundTime;
	}
}
