using System.Collections.Generic;

namespace RiseAndSwine.Ui
{
	public interface IComplexVisibilityObject
	{
		List<ComplexVisibilityManager.Condition> ShowConditions { get; }

		List<ComplexVisibilityManager.Condition> HideConditions { get; }

		void OnStateChanged(bool newState);
	}
}
