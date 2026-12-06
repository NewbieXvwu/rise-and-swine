using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class SliderToggle : Widget
	{
		private bool IsToggled
		{
			get
			{
				return episodeSelector != null && episodeSelector.IsRotated;
			}
		}

		private void Awake()
		{
			hudCamera = Singleton<GuiManager>.Instance.FindCamera();
			slider = transform.Find("Slider");
			leftIcon = transform.Find("LeftIcon");
			rightIcon = transform.Find("RightIcon");
			if (slider == null)
			{
				return;
			}
			sliderLeftPosition = slider.localPosition;
			sliderRightPosition = Vector3.up * sliderLeftPosition.y + Vector3.right * Mathf.Abs(sliderLeftPosition.x);
		}

		private void Start()
		{
			slider.localPosition = ((!IsToggled) ? sliderLeftPosition : sliderRightPosition);
		}

		private void Update()
		{
			if (leftIcon != null)
			{
				leftIcon.localScale = Vector3.Lerp(leftIcon.localScale, (!IsToggled) ? (Vector3.one * 1.2f) : Vector3.one, Time.deltaTime * 20f);
			}
			if (rightIcon != null)
			{
				rightIcon.localScale = Vector3.Lerp(rightIcon.localScale, (!IsToggled) ? Vector3.one : (Vector3.one * 1.2f), Time.deltaTime * 20f);
			}
			if (isDragging)
			{
				if (wasToggled != IsToggled && m_toggleSound && Time.realtimeSinceStartup - lastTimeToggleSoundPlayed > m_toggleSound.clip.length * 0.3f)
				{
					Singleton<AudioManager>.Instance.Play2dEffect(m_toggleSound);
					lastTimeToggleSoundPlayed = Time.realtimeSinceStartup;
				}
				GuiManager.Pointer pointer = GuiManager.GetPointer();
				if (pointer.widget != this)
				{
					OnInput(new InputEvent(InputEvent.EventType.Release, pointer.position));
				}
				wasToggled = IsToggled;
				return;
			}
			wasToggled = IsToggled;
			if (freezeFrames > 0)
			{
				freezeFrames--;
				return;
			}
			slider.localPosition = Vector3.Lerp(slider.localPosition, (!IsToggled) ? sliderLeftPosition : sliderRightPosition, Time.deltaTime * 20f);
		}

		protected override void OnInput(InputEvent input)
		{
			if (slider == null)
			{
				return;
			}
			if (episodeSelector != null && episodeSelector.IsRotating)
			{
				return;
			}
			InputEvent.EventType type = input.type;
			if (type != InputEvent.EventType.Press)
			{
				if (type != InputEvent.EventType.Release)
				{
					if (type == InputEvent.EventType.Drag)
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
				toggleStateAtPress = IsToggled;
				pressStartTime = Time.realtimeSinceStartup;
				isDragging = true;
				lastDragPosition = position;
				if (episodeSelector != null)
				{
					episodeSelector.PrepareRotation();
				}
			}
			else if (isDragging)
			{
				isDragging = false;
				Vector3 vector = hudCamera.WorldToScreenPoint(transform.position);
				bool flag = toggleStateAtPress == IsToggled && Time.realtimeSinceStartup - pressStartTime < clickThreshold && ((!toggleStateAtPress && lastDragPosition.x > vector.x) || (toggleStateAtPress && lastDragPosition.x < vector.x));
				if (m_toggleSound && flag)
				{
					Singleton<AudioManager>.Instance.Play2dEffect(m_toggleSound);
				}
				if (flag || forceToggle)
				{
					freezeFrames = 4;
				}
				if (episodeSelector != null)
				{
					episodeSelector.ReleaseRotation(flag || forceToggle);
				}
			}
		}

		private void OnDrag(Vector3 position)
		{
			if (!isDragging)
			{
				return;
			}
			slider.position += Vector3.right * ((position - lastDragPosition) * (20f / (float)Screen.height)).x;
			if (slider.localPosition.x < sliderLeftPosition.x)
			{
				slider.localPosition = sliderLeftPosition;
			}
			else if (slider.localPosition.x > sliderRightPosition.x)
			{
				slider.localPosition = sliderRightPosition;
			}
			lastDragPosition = position;
			if (episodeSelector != null)
			{
				episodeSelector.SetRotation(slider.localPosition.x / sliderRightPosition.x);
			}
		}

		[SerializeField]
		private CompactEpisodeSelector episodeSelector;

		[SerializeField]
		private float clickThreshold = 1f;

		[SerializeField]
		public AudioSource m_toggleSound;

		private Camera hudCamera;

		private Transform leftIcon;

		private Transform rightIcon;

		private Transform slider;

		private bool isDragging;

		private Vector3 lastDragPosition = Vector3.zero;

		private Vector3 sliderLeftPosition = Vector3.zero;

		private Vector3 sliderRightPosition = Vector3.zero;

		private float pressStartTime;

		private bool toggleStateAtPress;

		private int freezeFrames;

		private bool wasToggled;

		private float lastTimeToggleSoundPlayed;
	}
}
