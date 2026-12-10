using UnityEngine;

namespace RiseAndSwine.Ui
{
	/// <summary>
	/// Closes, confirms or opens a text dialog. The sandbox and race level
	/// buttons that open an unlock dialog get one at run time (Set), where
	/// they called MethodCaller.SetMethod before.
	/// </summary>
	public sealed class TextDialogAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs and scenes: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			Close = 1,
			Confirm = 2,
			Open = 3,
		}

		[SerializeField]
		private TextDialog m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		/// <summary>Which method a press calls.</summary>
		public Kind CurrentKind => m_kind;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.Close:
					m_target.Close();
					break;
				case Kind.Confirm:
					m_target.Confirm();
					break;
				case Kind.Open:
					m_target.Open();
					break;
				default:
					Debug.LogError(nameof(TextDialogAction) + " on " + name + " has no kind", this);
					break;
			}
		}

		/// <summary>What MethodCaller.SetMethod(target, method) did; for Button.SetAction.</summary>
		public TextDialogAction Set(TextDialog target, Kind kind)
		{
			RequireTarget(target);
			m_target = target;
			m_kind = kind;
			return this;
		}
	}
}
