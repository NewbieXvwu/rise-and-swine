using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class Widget : MonoBehaviour
	{
		public virtual void SetListener(WidgetListener listener)
		{
		}

		public void SendInput(InputEvent input)
		{
			if (transform.parent && transform.parent.GetComponent<Widget>())
			{
				transform.parent.GetComponent<Widget>().SendInput(input);
			}
			OnInput(input);
		}

		public void Activate()
		{
			if (transform.parent && transform.parent.GetComponent<Widget>())
			{
				transform.parent.GetComponent<Widget>().Activate();
			}
			OnActivate();
		}

		public void Release()
		{
			if (transform.parent && transform.parent.GetComponent<Widget>())
			{
				transform.parent.GetComponent<Widget>().Release();
			}
			OnRelease();
		}

		public virtual bool AllowMultitouch()
		{
			return false;
		}

		public virtual void Select()
		{
		}

		public virtual void Deselect()
		{
		}

		protected virtual void OnInput(InputEvent input)
		{
		}

		protected virtual void OnActivate()
		{
		}

		protected virtual void OnRelease()
		{
		}
	}
}
