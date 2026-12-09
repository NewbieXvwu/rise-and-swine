using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>
	/// Tells the player that an episode's content is limited. ContentLock
	/// gives its episode button one at run time (Set), where it called
	/// MethodCaller.SetMethod before.
	/// </summary>
	public sealed class ContentLockAction : PressAction
	{
		[SerializeField]
		private ContentLock m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.ShowContentLimitNotification();
		}

		/// <summary>What MethodCaller.SetMethod(target, method) did; for Button.SetAction.</summary>
		public ContentLockAction Set(ContentLock target)
		{
			RequireTarget(target);
			m_target = target;
			return this;
		}
	}
}
