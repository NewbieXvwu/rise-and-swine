using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class ResourceBarItem : WPFMonoBehaviour
	{
		// A hidden item sits this far above its shown position.
		private const float HiddenOffset = 3f;

		public float Width
		{
			get
			{
				return paddingLeft + paddingRight;
			}
		}

		public float PaddingLeft
		{
			get
			{
				return paddingLeft;
			}
		}

		public float PaddingRight
		{
			get
			{
				return paddingRight;
			}
		}

		public bool IsShowing
		{
			get
			{
				return show;
			}
		}

		public bool IsEnabled { get; private set; }

		public void SetItem(bool show, bool enable)
		{
			this.show = show;
			IsEnabled = enable;
			transform.localPosition = Vector3.right * transform.localPosition.x + Vector3.up * ((!show) ? HiddenOffset : 0f);
			if (enabledObjects != null)
			{
				enabledObjects.SetActive(enable);
			}
			if (CachedCollider != null)
			{
				CachedCollider.enabled = enable;
			}
			if (show)
			{
				MessageDispatch.Send<IShowButtonReceiver>(gameObject, r => r.OnShowButton(gameObject));
			}
			else
			{
				MessageDispatch.Send<IHideButtonReceiver>(gameObject, r => r.OnHideButton(gameObject));
			}
			if (enable)
			{
				MessageDispatch.Send<IEnableButtonReceiver>(gameObject, r => r.OnEnableButton(gameObject));
			}
			else
			{
				MessageDispatch.Send<IDisableButtonReceiver>(gameObject, r => r.OnDisableButton(gameObject));
			}
			isInit = true;
		}

		public void SetHorizontalPosition(float horizontalPosition)
		{
			transform.localPosition = new Vector3(horizontalPosition, transform.localPosition.y, transform.localPosition.z);
		}

		private void OnDrawGizmos()
		{
			if (transform != null)
			{
				Gizmos.color = Color.white;
				float d = paddingRight - paddingLeft;
				Gizmos.DrawWireCube(transform.position + Vector3.right * d * 0.5f, Vector3.right * Width + Vector3.up * 2f);
			}
		}

		[SerializeField]
		private GameObject enabledObjects;

		[SerializeField]
		private float paddingLeft;

		[SerializeField]
		private float paddingRight;

		private bool show = true;

		private Vector3 targetPosition = Vector3.zero;

		private bool isInit;
	}
}
