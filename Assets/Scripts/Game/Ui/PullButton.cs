using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Ui
{
	public class PullButton : Widget
	{
		// A full turn, in degrees: Unity reports the rotation as 0 to 360, the
		// pull works on the same angle as a negative value.
		private const float FullTurnDegrees = 360f;

		// How fast a released handle springs back to its resting place, as a
		// fraction of the way per second.
		private const float ReturnSpeed = 20f;

		// How fast a tapped handle is pulled back from the activated place, as
		// a fraction of the way per second (a third of a second in all).
		private const float TapReturnSpeed = 3f;

		// A press released sooner than this, in seconds, counts as a tap.
		private const float DefaultTapThresholdSeconds = 0.1f;

		// The action a pull calls; it replaces the method name that Activate
		// sent to callObject (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md).
		public PressAction Action => m_action;

		private void Awake()
		{
			hudCamera = GameObject.Find("HUDCamera").GetComponent<Camera>();
			// As Button.Awake does for its action.
			if (m_action != null)
			{
				m_action.Prepare();
			}
		}

		private void Update()
		{
			if (!isDragging && !isLocked)
			{
				PullType pullType = this.pullType;
				if (pullType != PullButton.PullType.Position)
				{
					if (pullType == PullButton.PullType.Rotation)
					{
						float angle = targetTf.localEulerAngles.z;
						if (angle > 0f)
						{
							angle -= FullTurnDegrees;
						}
						targetTf.localEulerAngles = Vector3.Slerp(Vector3.forward * angle, originalPosition, Time.deltaTime * ReturnSpeed);
					}
				}
				else
				{
					targetTf.localPosition = Vector3.Lerp(targetTf.localPosition, originalPosition, Time.deltaTime * ReturnSpeed);
				}
			}
		}

		public void LockDragging(bool lockDragging)
		{
			isLocked = lockDragging;
		}

		public void SetPositionOffset(Vector3 positionOffset)
		{
			PullType pullType = this.pullType;
			if (pullType != PullButton.PullType.Position)
			{
				if (pullType == PullButton.PullType.Rotation)
				{
					targetTf.localEulerAngles = originalPosition + positionOffset;
				}
			}
			else
			{
				targetTf.localPosition = originalPosition + positionOffset;
			}
		}

		protected override void OnInput(InputEvent input)
		{
			base.OnInput(input);
			if (isLocked)
			{
				return;
			}
			if (input.type == InputEvent.EventType.Press)
			{
				touchStartTime = Time.realtimeSinceStartup;
				lastPosition = hudCamera.ScreenToWorldPoint(input.position);
				isDragging = true;
			}
			else if (input.type == InputEvent.EventType.Release)
			{
				if (Time.realtimeSinceStartup - touchStartTime < tapThresholdTime)
				{
					StartCoroutine(ActivateSequence());
				}
				isDragging = false;
			}
			else if (input.type == InputEvent.EventType.Drag && isDragging)
			{
				Vector3 worldPosition = hudCamera.ScreenToWorldPoint(input.position);
				float dragDelta = (worldPosition.y - lastPosition.y) * dragScale;
				lastPosition = worldPosition;
				PullType pullType = this.pullType;
				if (pullType != PullButton.PullType.Position)
				{
					if (pullType == PullButton.PullType.Rotation)
					{
						float angle = targetTf.localEulerAngles.z;
						if (angle > 0f)
						{
							angle -= FullTurnDegrees;
						}
						float newAngle = angle + dragDelta;
						if (newAngle < activatePosition.z)
						{
							targetTf.localEulerAngles = activatePosition;
							Activate();
						}
						else if (newAngle > originalPosition.z)
						{
							targetTf.localEulerAngles = originalPosition;
						}
						else
						{
							targetTf.localEulerAngles = Vector3.forward * newAngle;
						}
					}
				}
				else
				{
					targetTf.Translate(Vector3.up * dragDelta);
					if (targetTf.localPosition.y < activatePosition.y)
					{
						targetTf.localPosition = activatePosition;
						Activate();
					}
					else if (targetTf.localPosition.y > originalPosition.y)
					{
						targetTf.localPosition = originalPosition;
					}
				}
			}
			else if (input.type == InputEvent.EventType.MouseLeave && isDragging)
			{
				isDragging = false;
			}
		}

		public bool IsActivating()
		{
			return isActivating;
		}

		private IEnumerator ActivateSequence()
		{
			if (isLocked)
			{
				yield break;
			}
			if (pullStartAudio)
			{
				pullStartAudio.Play2dEffect();
			}
			isLocked = true;
			isActivating = true;
			yield return null;
			isDragging = true;
			float fade = 1f;
			while (fade > 0f)
			{
				fade -= Time.deltaTime * TapReturnSpeed;
				PullType pullType = this.pullType;
				if (pullType != PullButton.PullType.Position)
				{
					if (pullType == PullButton.PullType.Rotation)
					{
						targetTf.localEulerAngles = Vector3.Slerp(activatePosition, originalPosition, fade);
					}
				}
				else
				{
					targetTf.localPosition = Vector3.Lerp(activatePosition, originalPosition, fade);
				}
				yield return null;
			}
			isActivating = false;
			Activate();
			isLocked = false;
			yield break;
		}

		private new void Activate()
		{
			isDragging = false;
			// A migrated pull button has an action and no method name. The
			// action is called where the message was sent, before the end
			// sound, in the same frame.
			if (m_action != null && string.IsNullOrEmpty(methodToCall))
			{
				m_action.Invoke();
			}
			else if (callObject != null && !string.IsNullOrEmpty(methodToCall))
			{
				callObject.SendMessage(methodToCall, SendMessageOptions.DontRequireReceiver);
			}
			if (pullEndAudio)
			{
				pullEndAudio.Play2dEffect();
			}
		}

		[SerializeField]
		private PullType pullType;

		[SerializeField]
		private GameObject callObject;

		[SerializeField]
		private string methodToCall;

		[SerializeField]
		private PressAction m_action;

		[SerializeField]
		private Transform targetTf;

		[SerializeField]
		private Vector3 originalPosition;

		[SerializeField]
		private Vector3 activatePosition;

		[FormerlySerializedAs("tapTresholdTime")]
		[SerializeField]
		private float tapThresholdTime = DefaultTapThresholdSeconds;

		[SerializeField]
		private float dragScale = 1f;

		[SerializeField]
		private PlayBundleAudio pullStartAudio;

		[SerializeField]
		private PlayBundleAudio pullEndAudio;

		private bool isDragging;

		private bool isLocked;

		private Vector3 lastPosition;

		private Camera hudCamera;

		private float touchStartTime;

		private bool isActivating;

		public enum PullType
		{
			Position,
			Rotation
		}
	}
}
