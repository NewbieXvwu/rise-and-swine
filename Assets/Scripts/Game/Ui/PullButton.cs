using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Ui
{
	public class PullButton : Widget
	{
		private void Awake()
		{
			hudCamera = GameObject.Find("HUDCamera").GetComponent<Camera>();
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
						float num = targetTf.localEulerAngles.z;
						if (num > 0f)
						{
							num -= 360f;
						}
						targetTf.localEulerAngles = Vector3.Slerp(Vector3.forward * num, originalPosition, Time.deltaTime * 20f);
					}
				}
				else
				{
					targetTf.localPosition = Vector3.Lerp(targetTf.localPosition, originalPosition, Time.deltaTime * 20f);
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
				Vector3 vector = hudCamera.ScreenToWorldPoint(input.position);
				float num = (vector.y - lastPosition.y) * dragScale;
				lastPosition = vector;
				PullType pullType = this.pullType;
				if (pullType != PullButton.PullType.Position)
				{
					if (pullType == PullButton.PullType.Rotation)
					{
						float num2 = targetTf.localEulerAngles.z;
						if (num2 > 0f)
						{
							num2 -= 360f;
						}
						float num3 = num2 + num;
						if (num3 < activatePosition.z)
						{
							targetTf.localEulerAngles = activatePosition;
							Activate();
						}
						else if (num3 > originalPosition.z)
						{
							targetTf.localEulerAngles = originalPosition;
						}
						else
						{
							targetTf.localEulerAngles = Vector3.forward * num3;
						}
					}
				}
				else
				{
					targetTf.Translate(Vector3.up * num);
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
				fade -= Time.deltaTime * 3f;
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
			if (callObject != null && !string.IsNullOrEmpty(methodToCall))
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
		private Transform targetTf;

		[SerializeField]
		private Vector3 originalPosition;

		[SerializeField]
		private Vector3 activatePosition;

		[FormerlySerializedAs("tapTresholdTime")]
		[SerializeField]
		private float tapThresholdTime = 0.1f;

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
