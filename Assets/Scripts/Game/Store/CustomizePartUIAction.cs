using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Store
{
	/// <summary>
	/// Picks a part skin in the customization listing. CustomizePartUI gives
	/// each skin icon its action at run time (Set), where it called
	/// MethodCaller.SetMethod before.
	/// </summary>
	public sealed class CustomizePartUIAction : PressAction
	{
		[SerializeField]
		private CustomizePartUI m_target;

		// The part's BasePart.PartType number.
		[SerializeField]
		private int m_partTypeIndex;

		// The skin's index among the part's custom parts.
		[SerializeField]
		private int m_partIndex;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.CustomButtonPressed(m_partTypeIndex, m_partIndex);
		}

		/// <summary>What MethodCaller.SetMethod(target, method, { partTypeIndex, partIndex }) did; for Button.SetAction.</summary>
		public CustomizePartUIAction Set(CustomizePartUI target, int partTypeIndex, int partIndex)
		{
			RequireTarget(target);
			m_target = target;
			m_partTypeIndex = partTypeIndex;
			m_partIndex = partIndex;
			return this;
		}
	}
}
