#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RiseAndSwine.Messages;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseAndSwine.MessageTests
{
	/// <summary>Checks MessageDispatch against Unity's SendMessage.</summary>
	// MessageDispatch replaces SendMessage(..., DontRequireReceiver) in game code.
	// Each test builds the same objects twice, sends once with Unity's SendMessage
	// and once with MessageDispatch, and expects the same receivers in the same
	// order. The expected lists document what Unity does.
	public sealed class MessageDispatchTests
	{
		private readonly List<GameObject> m_objects = new List<GameObject>();

		[TearDown]
		public void TearDown()
		{
			foreach (GameObject gameObject in m_objects)
			{
				Object.DestroyImmediate(gameObject);
			}
			m_objects.Clear();
			MessageProbeBase.Log.Clear();
		}

		[Test]
		public void ComponentsReceiveInTheirOrderOnTheObject()
		{
			Check(new[] { "a", "b", "c" }, () =>
			{
				GameObject gameObject = Create("go");
				Probe<MessageProbe>(gameObject, "a");
				gameObject.AddComponent<BoxCollider>();
				Probe<MessageProbe>(gameObject, "b");
				Probe<MessageProbe>(gameObject, "c");
				return gameObject;
			}, Send, Dispatch);
		}

		[Test]
		public void DisabledComponentsReceive()
		{
			Check(new[] { "a", "b" }, () =>
			{
				GameObject gameObject = Create("go");
				Probe<MessageProbe>(gameObject, "a").enabled = false;
				Probe<MessageProbe>(gameObject, "b");
				return gameObject;
			}, Send, Dispatch);
		}

		[Test]
		public void InactiveObjectsDoNotReceive()
		{
			Check(new string[0], () =>
			{
				GameObject gameObject = Create("go");
				Probe<MessageProbe>(gameObject, "a");
				gameObject.SetActive(false);
				return gameObject;
			}, Send, Dispatch);
		}

		[Test]
		public void ObjectsUnderAnInactiveParentDoNotReceive()
		{
			Check(new string[0], () =>
			{
				GameObject parent = Create("parent");
				GameObject child = Create("child", parent);
				Probe<MessageProbe>(child, "a");
				parent.SetActive(false);
				return child;
			}, Send, Dispatch);
		}

		[Test]
		public void UpwardsVisitsTheObjectThenEachAncestor()
		{
			Check(new[] { "leaf", "leaf2", "mid", "root" }, () =>
			{
				GameObject root = Create("root");
				GameObject mid = Create("mid", root);
				GameObject leaf = Create("leaf", mid);
				GameObject sibling = Create("sibling", mid);
				Probe<MessageProbe>(root, "root");
				Probe<MessageProbe>(mid, "mid");
				Probe<MessageProbe>(leaf, "leaf");
				Probe<MessageProbe>(leaf, "leaf2");
				Probe<MessageProbe>(sibling, "sibling");
				return leaf;
			}, SendUpwards, DispatchUpwards);
		}

		[Test]
		public void UpwardsSkipsInactiveObjectsButNotTheirActiveAncestors()
		{
			Check(new[] { "root" }, () =>
			{
				GameObject root = Create("root");
				GameObject mid = Create("mid", root);
				GameObject leaf = Create("leaf", mid);
				Probe<MessageProbe>(root, "root");
				Probe<MessageProbe>(mid, "mid");
				Probe<MessageProbe>(leaf, "leaf");
				mid.SetActive(false);
				return leaf;
			}, SendUpwards, DispatchUpwards);
		}

		[Test]
		public void AnExceptionIsLoggedAndTheOtherReceiversStillRun()
		{
			Check(new[] { "a", "b", "after" }, () =>
			{
				GameObject gameObject = Create("go");
				Probe<MessageProbe>(gameObject, "a").throws = true;
				Probe<MessageProbe>(gameObject, "b");
				return gameObject;
			}, gameObject =>
			{
				LogAssert.Expect(LogType.Exception, new Regex("MessageProbe a"));
				Send(gameObject);
				MessageProbeBase.Log.Add("after");
			}, gameObject =>
			{
				LogAssert.Expect(LogType.Exception, new Regex("MessageProbe a"));
				Dispatch(gameObject);
				MessageProbeBase.Log.Add("after");
			});
		}

		[Test]
		public void NoReceiverIsNotAnError()
		{
			Check(new string[0], () => Create("go"), Send, Dispatch);
		}

		[Test]
		public void TextUpdatedWithTheObjectReachesBothKindsOfReceiverInOrder()
		{
			Check(new[] { "leaf(leaf)", "leaf-none", "root(leaf)", "root-none" }, () =>
			{
				GameObject root = Create("root");
				GameObject leaf = Create("leaf", root);
				Probe<MessageProbe>(leaf, "leaf").logArgument = true;
				Probe<MessageProbeNoArgument>(leaf, "leaf-none");
				Probe<MessageProbe>(root, "root").logArgument = true;
				Probe<MessageProbeNoArgument>(root, "root-none");
				return leaf;
			}, SendUpwards, TextUpdatedMessage.SendUpwards);
		}

		[Test]
		public void TextUpdatedWithoutAValueOnlyReachesReceiversWithoutAParameter()
		{
			Check(new[] { "none" }, () =>
			{
				GameObject gameObject = Create("go");
				Probe<MessageProbe>(gameObject, "a");
				Probe<MessageProbeNoArgument>(gameObject, "none");
				return gameObject;
			}, gameObject =>
			{
				// SendMessage skips the receiver that needs a value and says so.
				LogAssert.Expect(LogType.Error, new Regex("Calling function TextUpdated with no parameters but the function requires 1"));
				gameObject.SendMessage("TextUpdated", SendMessageOptions.DontRequireReceiver);
			}, gameObject => TextUpdatedMessage.Send(gameObject.transform));
		}

		// Not used by MessageDispatch; documents why a class keeps only the most
		// derived receiver when a base class has a private method of the same name
		// (LevelRigidbody and BridgeStep).
		[Test]
		public void SendMessageCallsOnlyTheMostDerivedMethodOfAName()
		{
			GameObject gameObject = Create("go");
			gameObject.AddComponent<MessageProbeDerived>();
			gameObject.SendMessage("Shadowed", SendMessageOptions.DontRequireReceiver);
			gameObject.SendMessage("OnlyInBase", SendMessageOptions.DontRequireReceiver);
			CollectionAssert.AreEqual(new[] { "derived.Shadowed", "base.OnlyInBase" }, MessageProbeBase.Log);
		}

		private static void Send(GameObject gameObject)
		{
			gameObject.SendMessage("TextUpdated", gameObject, SendMessageOptions.DontRequireReceiver);
		}

		private static void Dispatch(GameObject gameObject)
		{
			MessageDispatch.Send<ITextObjectUpdatedReceiver>(gameObject, r => r.TextUpdated(gameObject));
		}

		private static void SendUpwards(GameObject gameObject)
		{
			gameObject.SendMessageUpwards("TextUpdated", gameObject, SendMessageOptions.DontRequireReceiver);
		}

		private static void DispatchUpwards(GameObject gameObject)
		{
			MessageDispatch.SendUpwards<ITextObjectUpdatedReceiver>(gameObject, r => r.TextUpdated(gameObject));
		}

		private void Check(string[] expected, Func<GameObject> build, Action<GameObject> send, Action<GameObject> dispatch)
		{
			send(build());
			CollectionAssert.AreEqual(expected, MessageProbeBase.Log, "SendMessage");
			TearDown();
			dispatch(build());
			CollectionAssert.AreEqual(expected, MessageProbeBase.Log, "MessageDispatch");
		}

		private GameObject Create(string name, GameObject parent = null)
		{
			var gameObject = new GameObject(name);
			if (parent != null)
			{
				gameObject.transform.SetParent(parent.transform);
			}
			else
			{
				m_objects.Add(gameObject);
			}
			return gameObject;
		}

		private static T Probe<T>(GameObject gameObject, string label) where T : MessageProbeBase
		{
			T probe = gameObject.AddComponent<T>();
			probe.label = label;
			return probe;
		}
	}
}
#endif
