using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class RigidbodyFreezer : WPFMonoBehaviour
	{
		private void Start()
		{
			EventManager.Connect(new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
			frozen = false;
			rigidbodies = GetComponentsInChildren<Rigidbody>(true);
			origConstraints = new RigidbodyConstraints[rigidbodies.Length];
			for (int i = 0; i < rigidbodies.Length; i++)
			{
				origConstraints[i] = rigidbodies[i].constraints;
			}
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
		}

		private void Update()
		{
			CheckDistance();
		}

		private void ReceiveUIEvent(UIEvent data)
		{
			UIEvent.Type type = data.type;
			if (type == UIEvent.Type.Play)
			{
				Freeze();
				FindContraption();
			}
		}

		private void FindContraption()
		{
			if (contraptionTf == null)
			{
				BasePart basePart = WPFMonoBehaviour.levelManager.ContraptionRunning.FindPart(BasePart.PartType.Pig);
				if (basePart)
				{
					contraptionTf = basePart.transform;
				}
			}
			if (contraptionTf == null)
			{
			}
		}

		private void Freeze()
		{
			for (int i = 0; i < rigidbodies.Length; i++)
			{
				if (rigidbodies[i])
				{
					rigidbodies[i].constraints = RigidbodyConstraints.FreezeAll;
					rigidbodies[i].Sleep();
				}
			}
			frozen = true;
		}

		private void Unfreeze()
		{
			for (int i = 0; i < rigidbodies.Length; i++)
			{
				rigidbodies[i].constraints = origConstraints[i];
				rigidbodies[i].WakeUp();
			}
			frozen = false;
		}

		private void CheckDistance()
		{
			if (contraptionTf == null || (unfreezeOnce && !frozen))
			{
				return;
			}
			if ((contraptionTf.position - transform.position).sqrMagnitude < sqrDistanceLimit)
			{
				if (!frozen)
				{
					return;
				}
				Unfreeze();
			}
			else
			{
				if (frozen)
				{
					return;
				}
				Freeze();
			}
		}

		public float sqrDistanceLimit = 500f;

		public bool unfreezeOnce = true;

		private const string CONTRAPTION_NAME = "Part_Pig_01_SET(Clone)(Clone)";

		private Transform contraptionTf;

		private Rigidbody[] rigidbodies;

		private RigidbodyConstraints[] origConstraints;

		private bool frozen;
	}
}
