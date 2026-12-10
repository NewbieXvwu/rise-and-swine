using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class ObjectDeserializer
	{
		// Lets the Editor level baker (Assets/Editor/LevelBake) account for every
		// name the level data sets, so its report can show where each value went.
		// The game never sets one.
		public interface IObserver
		{
			// A value was written: to this field or property, or, when member is
			// null, through one of the engine cases below (Transform, Camera,
			// BoxCollider, Behaviour.enabled, a ParticleSystem module).
			void Applied(object target, string name, MemberInfo member);

			// A name the reader drops, as the game always has: the ignore list,
			// HingeJoint blocks, ParticleSystem values it never used, names that
			// match nothing (logged unless they are known mismatches), and values
			// and blocks of types it does not read (logged).
			void Skipped(object target, string name);

			// The data names a component the object does not have, so the reader
			// added it.
			void ComponentAdded(Component component);

			// Right before the reader sets a value of an engine component (anything
			// but a MonoBehaviour field), with the exact value it passes.
			void EngineSet(Component component, string name, object value);
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			ObjectDeserializer.Observer = null;
		}

		public static IObserver Observer { get; set; }

		public static void ReadFile(GameObject obj, ObjectDeserializer.ObjectReader reader)
		{
			ObjectDeserializer.PropertyData propertyData = reader.ReadTypeAndName();
			if (propertyData.type == "GameObject" && propertyData.name == obj.name)
			{
				ObjectDeserializer.ReadObject(obj, 1, reader);
			}
		}

		private static void ReadObject(GameObject obj, int depth, ObjectDeserializer.ObjectReader reader)
		{
			while (reader.GetIndentation() == depth)
			{
				ObjectDeserializer.PropertyData propertyData = reader.ReadTypeAndName();
				if (propertyData.type == "Component")
				{
					string componentTypeName;
					if (propertyData.name.Contains("."))
					{
						componentTypeName = propertyData.name.Substring(propertyData.name.LastIndexOf(".") + 1);
					}
					else
					{
						componentTypeName = propertyData.name;
					}
					Component targetComponent = obj.GetComponent(componentTypeName);
					if (targetComponent == null)
					{
						Type componentTypeByName = ComponentHelper.GetComponentTypeByName(componentTypeName);
						if (componentTypeByName == null)
						{
							// The level data names the component class; a renamed class
							// is skipped here, so it must not be silent. The name checker
							// (tools/namecheck) fails on this before it ships.
							Debug.LogError("ObjectDeserializer: level data for " + obj.name + " names component " + propertyData.name + ", which is not a component type");
							ObjectDeserializer.Observer?.Skipped(obj, propertyData.name);
						}
						targetComponent = (componentTypeByName == null) ? null : obj.AddComponent(componentTypeByName);
						if (targetComponent is Joint)
						{
							JointDefaults.ResetAnchor((Joint)targetComponent);
						}
						if (targetComponent != null)
						{
							ObjectDeserializer.Observer?.ComponentAdded(targetComponent);
						}
					}
					if (targetComponent != null)
					{
						if (targetComponent is ParticleSystem)
						{
							ObjectDeserializer.ReadParticleSystem((ParticleSystem)targetComponent, depth + 1, reader);
						}
						else
						{
							ObjectDeserializer.ReadComponent(targetComponent, depth + 1, reader);
						}
					}
				}
				else if (propertyData.type == "GameObject")
				{
					GameObject childObject = obj.transform.Find(propertyData.name).gameObject;
					if (childObject)
					{
						ObjectDeserializer.ReadObject(childObject, depth + 1, reader);
					}
				}
				else
				{
					// Only components and child objects are read here; anything
					// else is passed over, as it always was, but not silently. The
					// shipped levels have none (tools/namecheck).
					ObjectDeserializer.Observer?.Skipped(obj, propertyData.type + " " + propertyData.name);
					UnityEngine.Debug.LogError("ObjectDeserializer: level data for " + obj.name + " has a " + propertyData.type + " block (" + propertyData.name + "), which the reader does not read; it is ignored.");
				}
			}
		}

		private static void ReadComponent(object component, int depth, ObjectDeserializer.ObjectReader reader)
		{
			while (reader.GetIndentation() == depth)
			{
				ObjectDeserializer.PropertyData propertyData = reader.ReadProperty();
				if (propertyData.type == "Integer")
				{
					ObjectDeserializer.SetProperty(component, propertyData.name, propertyData.IntegerValue);
				}
				else if (propertyData.type == "Float")
				{
					ObjectDeserializer.SetProperty(component, propertyData.name, propertyData.FloatValue);
				}
				else if (propertyData.type == "String")
				{
					ObjectDeserializer.SetProperty(component, propertyData.name, propertyData.StringValue);
					reader.ReadProperty();
				}
				else if (propertyData.type == "Boolean")
				{
					ObjectDeserializer.SetProperty(component, propertyData.name, propertyData.BoolValue);
				}
				else if (propertyData.type == "Enum")
				{
					ObjectDeserializer.SetProperty(component, propertyData.name, propertyData.IntegerValue);
				}
				else if (propertyData.type == "Bounds")
				{
					ObjectDeserializer.SetProperty(component, propertyData.name, ObjectDeserializer.ReadBounds(depth + 1, reader));
				}
				else if (propertyData.type == "ObjectReference")
				{
					UnityEngine.Object referencedObject = reader.GetReferencedObject(propertyData.IntegerValue);
					if (referencedObject)
					{
						ObjectDeserializer.SetProperty(component, propertyData.name, referencedObject);
					}
					else
					{
						ObjectDeserializer.SetProperty(component, propertyData.name, null);
					}
					if (reader.GetIndentation() == depth + 1)
					{
						reader.ReadProperty();
					}
					if (reader.GetIndentation() == depth + 1)
					{
						reader.ReadProperty();
					}
				}
				else if (propertyData.type == "Array")
				{
					ObjectDeserializer.ReadArray(component, propertyData.name, depth + 1, reader);
				}
				else if (propertyData.type == "AnimationCurve")
				{
					ObjectDeserializer.ReadAnimationCurve(component, propertyData.name, depth + 1, reader);
				}
				else if (propertyData.type == "Generic" || propertyData.type == "Color" || propertyData.type == "Vector2" || propertyData.type == "Vector3" || propertyData.type == "Rect" || propertyData.type == "16" || propertyData.type == "Quaternion")
				{
					FieldInfo field = component.GetType().GetField(propertyData.name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? ObjectDeserializer.LegacyField(component.GetType(), propertyData.name);
					if (field != null)
					{
						ObjectDeserializer.Observer?.Applied(component, propertyData.name, field);
						object fieldValue = field.GetValue(component);
						ObjectDeserializer.ReadGeneric(fieldValue, depth + 1, reader);
						if (field.FieldType.IsValueType)
						{
							field.SetValue(component, fieldValue);
						}
					}
					else if (component is Camera && propertyData.name == "m_BackGroundColor")
					{
						ObjectDeserializer.Observer?.Applied(component, propertyData.name, null);
						object colorValue = default(Color);
						ObjectDeserializer.ReadGeneric(colorValue, depth + 1, reader);
						ObjectDeserializer.Observer?.EngineSet((Component)component, propertyData.name, colorValue);
						((Camera)component).backgroundColor = (Color)colorValue;
					}
					else if (component is BoxCollider && propertyData.name == "m_Center")
					{
						ObjectDeserializer.Observer?.Applied(component, propertyData.name, null);
						Vector3 center = ((BoxCollider)component).center;
						object centerValue = new Vector3(center.x, center.y, center.z);
						ObjectDeserializer.ReadGeneric(centerValue, depth + 1, reader);
						ObjectDeserializer.Observer?.EngineSet((Component)component, propertyData.name, centerValue);
						((BoxCollider)component).center = (Vector3)centerValue;
					}
					else if (component is BoxCollider && propertyData.name == "m_Size")
					{
						ObjectDeserializer.Observer?.Applied(component, propertyData.name, null);
						Vector3 size = ((BoxCollider)component).size;
						object sizeValue = new Vector3(size.x, size.y, size.z);
						ObjectDeserializer.ReadGeneric(sizeValue, depth + 1, reader);
						ObjectDeserializer.Observer?.EngineSet((Component)component, propertyData.name, sizeValue);
						((BoxCollider)component).size = (Vector3)sizeValue;
					}
					else if (component is Transform && propertyData.name == "m_LocalRotation")
					{
						ObjectDeserializer.Observer?.Applied(component, propertyData.name, null);
						Quaternion localRotation = ((Transform)component).localRotation;
						object rotationValue = new Quaternion(localRotation.x, localRotation.y, localRotation.z, localRotation.w);
						ObjectDeserializer.ReadGeneric(rotationValue, depth + 1, reader);
						ObjectDeserializer.Observer?.EngineSet((Component)component, propertyData.name, rotationValue);
						((Transform)component).localRotation = (Quaternion)rotationValue;
					}
					else if (component is Transform && propertyData.name == "m_LocalPosition")
					{
						ObjectDeserializer.Observer?.Applied(component, propertyData.name, null);
						Vector3 localPosition = ((Transform)component).localPosition;
						object positionValue = new Vector3(localPosition.x, localPosition.y, localPosition.z);
						ObjectDeserializer.ReadGeneric(positionValue, depth + 1, reader);
						ObjectDeserializer.Observer?.EngineSet((Component)component, propertyData.name, positionValue);
						((Transform)component).localPosition = (Vector3)positionValue;
					}
					else if (component is Transform && propertyData.name == "m_LocalScale")
					{
						ObjectDeserializer.Observer?.Applied(component, propertyData.name, null);
						Vector3 localScale = ((Transform)component).localScale;
						object scaleValue = new Vector3(localScale.x, localScale.y, localScale.z);
						ObjectDeserializer.ReadGeneric(scaleValue, depth + 1, reader);
						ObjectDeserializer.Observer?.EngineSet((Component)component, propertyData.name, scaleValue);
						((Transform)component).localScale = (Vector3)scaleValue;
					}
					else if (component is HingeJoint)
					{
						ObjectDeserializer.Observer?.Skipped(component, propertyData.name);
					}
					else
					{
						ObjectDeserializer.Observer?.Skipped(component, propertyData.name);
						ObjectDeserializer.ReportMissing(component, propertyData.name);
					}
				}
				else
				{
					// A value of a type this reader does not read: its line is
					// consumed and the value ignored, as it always was, but not
					// silently. The shipped levels have none (tools/namecheck).
					ObjectDeserializer.Observer?.Skipped(component, propertyData.name);
					UnityEngine.Debug.LogError("ObjectDeserializer: level data gives " + component.GetType().Name + "." + propertyData.name + " a value of type " + propertyData.type + ", which the reader does not read; it is ignored.");
				}
			}
		}

		private static void ReadParticleSystemModule(ParticleSystem particleSystem, string module, int depth, ObjectDeserializer.ObjectReader reader)
		{
			while (reader.GetIndentation() == depth)
			{
				ObjectDeserializer.PropertyData propertyData = reader.ReadProperty();
				if (module == "InitialModule")
				{
					if (propertyData.type == "Generic" && propertyData.name == "startLifetime")
					{
						if (reader.GetIndentation() == depth + 1)
						{
							propertyData = reader.ReadProperty();
							ObjectDeserializer.Observer?.Applied(particleSystem, module + ".startLifetime", null);
							ObjectDeserializer.Observer?.EngineSet(particleSystem, module + ".startLifetime", propertyData.FloatValue);
							ParticleSystem.MainModule main = particleSystem.main;
							main.startLifetimeMultiplier = propertyData.FloatValue;
						}
					}
					else if (propertyData.type == "Generic" && propertyData.name == "startSpeed" && reader.GetIndentation() == depth + 1)
					{
						propertyData = reader.ReadProperty();
						ObjectDeserializer.Observer?.Applied(particleSystem, module + ".startSpeed", null);
						ObjectDeserializer.Observer?.EngineSet(particleSystem, module + ".startSpeed", propertyData.FloatValue);
						ParticleSystem.MainModule main = particleSystem.main;
						main.startSpeedMultiplier = propertyData.FloatValue;
					}
					else
					{
						ObjectDeserializer.Observer?.Skipped(particleSystem, module + "." + propertyData.name);
					}
				}
				else if (module == "EmissionModule")
				{
					string name = propertyData.name;
					if (propertyData.type == "Generic" && propertyData.name == "rate" && reader.GetIndentation() == depth + 1)
					{
						propertyData = reader.ReadProperty();
					}
					ObjectDeserializer.Observer?.Skipped(particleSystem, module + "." + name);
				}
				else
				{
					// The game never applied the ShapeModule's values either.
					ObjectDeserializer.Observer?.Skipped(particleSystem, module + "." + propertyData.name);
				}
			}
		}

		private static void ReadParticleSystem(ParticleSystem particleSystem, int depth, ObjectDeserializer.ObjectReader reader)
		{
			while (reader.GetIndentation() == depth)
			{
				ObjectDeserializer.PropertyData propertyData = reader.ReadProperty();
				if (propertyData.type == "Generic" && (propertyData.name == "InitialModule" || propertyData.name == "EmissionModule" || propertyData.name == "ShapeModule"))
				{
					ObjectDeserializer.ReadParticleSystemModule(particleSystem, propertyData.name, depth + 1, reader);
				}
				else
				{
					ObjectDeserializer.Observer?.Skipped(particleSystem, propertyData.name);
				}
			}
		}

		private static void SetProperty(object obj, string name, object value)
		{
			if (obj is Keyframe && name == "time")
			{
				name = "m_Time";
			}
			FieldInfo field = obj.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (field != null)
			{
				ObjectDeserializer.Observer?.Applied(obj, name, field);
				if (ObjectDeserializer.Observer != null && obj is Component engine && !(obj is MonoBehaviour))
				{
					ObjectDeserializer.Observer.EngineSet(engine, name, value);
				}
				field.SetValue(obj, value);
			}
			else
			{
				if (obj is Rigidbody && name == "m_IsKinematic")
				{
					name = "isKinematic";
				}
				PropertyInfo property = obj.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				if (property != null)
				{
					ObjectDeserializer.Observer?.Applied(obj, name, property);
					if (ObjectDeserializer.Observer != null && obj is Component engineComponent && !(obj is MonoBehaviour))
					{
						ObjectDeserializer.Observer.EngineSet(engineComponent, name, value);
					}
					property.SetValue(obj, value, null);
				}
				// A renamed member, by its old name: fields before properties, as
				// for current names, and before the engine cases below.
				else if ((field = ObjectDeserializer.LegacyField(obj.GetType(), name)) != null)
				{
					ObjectDeserializer.Observer?.Applied(obj, name, field);
					field.SetValue(obj, value);
				}
				else if ((property = ObjectDeserializer.LegacyProperty(obj.GetType(), name)) != null)
				{
					ObjectDeserializer.Observer?.Applied(obj, name, property);
					property.SetValue(obj, value, null);
				}
				else if (obj is Behaviour && name == "m_Enabled")
				{
					ObjectDeserializer.Observer?.Applied(obj, name, null);
					ObjectDeserializer.Observer?.EngineSet((Component)obj, name, value);
					((Behaviour)obj).enabled = (bool)value;
				}
				else if (obj is Camera && name == "orthographic size")
				{
					ObjectDeserializer.Observer?.Applied(obj, name, null);
					ObjectDeserializer.Observer?.EngineSet((Component)obj, name, value);
					((Camera)obj).orthographicSize = (float)value;
				}
				else if (obj is Keyframe && name == "inSlope")
				{
					field = obj.GetType().GetField("m_InTangent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
					ObjectDeserializer.Observer?.Applied(obj, name, field);
					field.SetValue(obj, value);
				}
				else if (obj is Keyframe && name == "outSlope")
				{
					field = obj.GetType().GetField("m_OutTangent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
					ObjectDeserializer.Observer?.Applied(obj, name, field);
					field.SetValue(obj, value);
				}
				else if (name == "m_ObjectHideFlags" || name == "m_EditorHideFlags" || name == "m_Name" || name == "m_PrefabParentObject" || name == "m_PrefabInternal" || name == "m_GameObject" || name == "m_EditorClassIdentifier" || name == "m_Script" || name == "m_Mesh" || name == "m_ConnectedBody" || name == "m_RootOrder" || name == "m_Mass")
				{
					ObjectDeserializer.Observer?.Skipped(obj, name);
				}
				else
				{
					ObjectDeserializer.Observer?.Skipped(obj, name);
					ObjectDeserializer.ReportMissing(obj, name);
				}
			}
		}

		// Level data names members by string; a name that matches nothing is
		// skipped, as it always was, but must not go unnoticed (a rename in code
		// would silently drop level values). The entries below are mismatches the
		// shipped data has always had; tools/namecheck/known-unresolved.txt lists
		// the same ones for the offline check.
		private static readonly HashSet<string> KnownUnresolved = new HashSet<string>
		{
			"HingeJoint.m_Axis",
			"HingeJoint.m_AutoConfigureConnectedAnchor",
			"HingeJoint.m_ConnectedAnchor",
			"LevelManager.m_currentContraptionIndex",
			"MeshRenderer.m_Enabled",
		};

		private static void ReportMissing(object target, string name)
		{
			string key = target.GetType().Name + "." + name;
			if (!ObjectDeserializer.KnownUnresolved.Contains(key))
			{
				UnityEngine.Debug.LogError("ObjectDeserializer: level data sets " + key + ", which does not exist; the value is ignored.");
			}
		}

		// Members renamed in code keep their level-data name in [LevelDataName].
		// A type's aliases are read once, the first time a name misses its
		// current members, so a level that only uses current names reads no
		// attributes, and later misses cost a dictionary lookup.
		private static readonly Dictionary<Type, ObjectDeserializer.LegacyNames> s_legacyNames = new Dictionary<Type, ObjectDeserializer.LegacyNames>();

		private static FieldInfo LegacyField(Type type, string name)
		{
			FieldInfo field;
			// No [LevelDataName] alias of that name: the caller goes on to the
			// names the engine handles, then reports the name as unknown.
			ObjectDeserializer.GetLegacyNames(type).Fields.TryGetValue(name, out field);
			return field;
		}

		private static PropertyInfo LegacyProperty(Type type, string name)
		{
			PropertyInfo property;
			// No [LevelDataName] alias of that name: the caller goes on to the
			// names the engine handles, then reports the name as unknown.
			ObjectDeserializer.GetLegacyNames(type).Properties.TryGetValue(name, out property);
			return property;
		}

		private static ObjectDeserializer.LegacyNames GetLegacyNames(Type type)
		{
			ObjectDeserializer.LegacyNames names;
			if (!ObjectDeserializer.s_legacyNames.TryGetValue(type, out names))
			{
				names = new ObjectDeserializer.LegacyNames(type);
				ObjectDeserializer.s_legacyNames.Add(type, names);
			}
			return names;
		}

		private sealed class LegacyNames
		{
			public readonly Dictionary<string, FieldInfo> Fields = new Dictionary<string, FieldInfo>(StringComparer.Ordinal);

			public readonly Dictionary<string, PropertyInfo> Properties = new Dictionary<string, PropertyInfo>(StringComparer.Ordinal);

			// The members GetField/GetProperty can return: the type's own and the
			// non-private ones of its base classes. tools/namecheck rejects
			// everything logged here before it ships.
			public LegacyNames(Type type)
			{
				foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
				{
					foreach (LevelDataNameAttribute attribute in field.GetCustomAttributes(typeof(LevelDataNameAttribute), false))
					{
						LegacyNames.Add(Fields, type, attribute.Name, field);
					}
				}
				foreach (PropertyInfo property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
				{
					foreach (LevelDataNameAttribute attribute in property.GetCustomAttributes(typeof(LevelDataNameAttribute), false))
					{
						if (!property.CanWrite || property.GetIndexParameters().Length != 0)
						{
							Debug.LogError("ObjectDeserializer: " + type.Name + "." + property.Name + " has [LevelDataName(\"" + attribute.Name + "\")] but no setter level data can use");
						}
						else
						{
							LegacyNames.Add(Properties, type, attribute.Name, property);
						}
					}
				}
			}

			private static void Add<T>(Dictionary<string, T> names, Type type, string name, T member) where T : MemberInfo
			{
				T other;
				if (names.TryGetValue(name, out other))
				{
					Debug.LogError("ObjectDeserializer: " + type.Name + "." + member.Name + " and " + other.Name + " both have [LevelDataName(\"" + name + "\")]; level data sets " + other.Name);
				}
				else
				{
					names.Add(name, member);
				}
			}
		}

		private static Bounds ReadBounds(int depth, ObjectDeserializer.ObjectReader reader)
		{
			Bounds bounds = default(Bounds);
			reader.GetIndentation();
			reader.ReadProperty();
			bounds.center = ObjectDeserializer.ReadVector3(depth + 1, reader);
			reader.GetIndentation();
			reader.ReadProperty();
			bounds.extents = ObjectDeserializer.ReadVector3(depth + 1, reader);
			return bounds;
		}

		private static Vector3 ReadVector3(int depth, ObjectDeserializer.ObjectReader reader)
		{
			Vector3 zero = Vector3.zero;
			for (int i = 0; i < 3; i++)
			{
				if (reader.GetIndentation() == depth)
				{
					ObjectDeserializer.PropertyData propertyData = reader.ReadProperty();
					if (propertyData.name == "x")
					{
						zero.x = propertyData.FloatValue;
					}
					else if (propertyData.name == "y")
					{
						zero.y = propertyData.FloatValue;
					}
					else if (propertyData.name == "z")
					{
						zero.z = propertyData.FloatValue;
					}
				}
			}
			return zero;
		}

		private static object GetDefaultValue(Type type)
		{
			object defaultValue = null;
			if (type == typeof(int))
			{
				defaultValue = 0;
			}
			else if (type == typeof(float))
			{
				defaultValue = 0f;
			}
			else if (type == typeof(string))
			{
				defaultValue = string.Empty;
			}
			else if (type == typeof(bool))
			{
				defaultValue = false;
			}
			else if (type == typeof(Bounds))
			{
				defaultValue = default(Bounds);
			}
			else if (type == typeof(Color))
			{
				defaultValue = default(Color);
			}
			else if (type == typeof(Vector2))
			{
				defaultValue = default(Vector2);
			}
			else if (type == typeof(Vector3))
			{
				defaultValue = default(Vector3);
			}
			else if (type == typeof(Quaternion))
			{
				defaultValue = default(Quaternion);
			}
			else if (type == typeof(Rect))
			{
				defaultValue = default(Rect);
			}
			else if (type == typeof(Keyframe))
			{
				defaultValue = default(Keyframe);
			}
			return defaultValue;
		}

		private static object ReadValueType(int depth, ObjectDeserializer.ObjectReader reader)
		{
			while (reader.GetIndentation() == depth)
			{
				ObjectDeserializer.PropertyData propertyData = reader.ReadProperty();
				if (propertyData.type == "Integer")
				{
					return propertyData.IntegerValue;
				}
				if (propertyData.type == "Float")
				{
					return propertyData.FloatValue;
				}
				if (propertyData.type == "String")
				{
					return propertyData.StringValue;
				}
				if (propertyData.type == "Boolean")
				{
					return propertyData.BoolValue;
				}
				if (propertyData.type == "Enum")
				{
					return propertyData.IntegerValue;
				}
				if (propertyData.type == "Bounds")
				{
					return ObjectDeserializer.ReadBounds(depth + 1, reader);
				}
				if (propertyData.type == "Color")
				{
					object colorValue = default(Color);
					ObjectDeserializer.ReadGeneric(colorValue, depth, reader);
					return colorValue;
				}
				if (propertyData.type == "Vector2")
				{
					object vector2Value = default(Vector2);
					ObjectDeserializer.ReadGeneric(vector2Value, depth, reader);
					return vector2Value;
				}
				if (propertyData.type == "Vector3")
				{
					object vector3Value = default(Vector3);
					ObjectDeserializer.ReadGeneric(vector3Value, depth, reader);
					return vector3Value;
				}
				if (propertyData.type == "Quaternion")
				{
					object quaternionValue = default(Quaternion);
					ObjectDeserializer.ReadGeneric(quaternionValue, depth, reader);
					return quaternionValue;
				}
				if (propertyData.type == "Rect")
				{
					object rectValue = default(Rect);
					ObjectDeserializer.ReadGeneric(rectValue, depth, reader);
					return rectValue;
				}
				if (propertyData.type == "Keyframe")
				{
					object keyframeValue = default(Keyframe);
					ObjectDeserializer.ReadGeneric(keyframeValue, depth, reader);
					return keyframeValue;
				}
			}
			return null;
		}

		private static void ReadGeneric(object obj, int depth, ObjectDeserializer.ObjectReader reader)
		{
			while (reader.GetIndentation() == depth)
			{
				ObjectDeserializer.ReadComponent(obj, depth, reader);
			}
		}

		private static Type FindListInterface(Type listType)
		{
			foreach (Type type in listType.GetInterfaces())
			{
				if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IList<>))
				{
					return type;
				}
			}
			return null;
		}

		private static void ReadAnimationCurve(object component, string fieldName, int depth, ObjectDeserializer.ObjectReader reader)
		{
			FieldInfo field = component.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? ObjectDeserializer.LegacyField(component.GetType(), fieldName);
			if (field == null)
			{
				ObjectDeserializer.Observer?.Skipped(component, fieldName);
				ObjectDeserializer.ReportMissing(component, fieldName);
				return;
			}
			ObjectDeserializer.Observer?.Applied(component, fieldName, field);
			object curve = field.GetValue(component);
			if (curve == null)
			{
				curve = Activator.CreateInstance(field.FieldType);
				field.SetValue(component, curve);
			}
			while (reader.GetIndentation() == depth)
			{
				ObjectDeserializer.PropertyData propertyData = reader.ReadProperty();
				Type type = curve.GetType();
				PropertyInfo property = type.GetProperty("keys", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				object keys = property.GetValue(curve, null);
				int length = 0;
				depth++;
				if (reader.GetIndentation() == depth)
				{
					propertyData = reader.ReadProperty();
					length = propertyData.IntegerValue;
				}
				IEnumerable keySequence = (IEnumerable)keys;
				Type keyType = null;
				Array keysArray = null;
				int keyIndex = 0;
				IEnumerator keyEnumerator = keySequence.GetEnumerator();
				try
				{
					while (keyEnumerator.MoveNext())
					{
						object key = keyEnumerator.Current;
						if (keysArray == null)
						{
							keyType = key.GetType();
							keysArray = Array.CreateInstance(keyType, length);
						}
						if (keysArray.GetLength(0) <= keyIndex)
						{
							break;
						}
						keysArray.SetValue(key, keyIndex);
						keyIndex++;
					}
				}
				finally
				{
					IDisposable keyEnumeratorDisposable;
					if ((keyEnumeratorDisposable = (keyEnumerator as IDisposable)) != null)
					{
						keyEnumeratorDisposable.Dispose();
					}
				}
				while (keysArray.GetLength(0) > keyIndex)
				{
					if (keysArray.GetValue(keyIndex) == null)
					{
						keysArray.SetValue(Activator.CreateInstance(keyType), keyIndex);
					}
					keyIndex++;
				}
				while (reader.GetIndentation() == depth)
				{
					propertyData = reader.ReadProperty();
					if (propertyData.type == "Element")
					{
						keyIndex = int.Parse(propertyData.name);
						while (reader.GetIndentation() == depth + 1)
						{
							propertyData = reader.ReadProperty();
							if (propertyData.type == "Generic" || propertyData.type == "Keyframe")
							{
								object arrayElement = keysArray.GetValue(keyIndex);
								ObjectDeserializer.ReadGeneric(arrayElement, depth + 1, reader);
								keysArray.SetValue(arrayElement, keyIndex);
							}
						}
					}
				}
				depth--;
				property.SetValue(curve, keysArray, null);
				field.SetValue(component, curve);
			}
		}

		private static void ReadArray(object component, string fieldName, int depth, ObjectDeserializer.ObjectReader reader)
		{
			FieldInfo field = component.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? ObjectDeserializer.LegacyField(component.GetType(), fieldName);
			if (field == null)
			{
				ObjectDeserializer.Observer?.Skipped(component, fieldName);
				ObjectDeserializer.ReportMissing(component, fieldName);
				return;
			}
			ObjectDeserializer.Observer?.Applied(component, fieldName, field);
			object listObject = field.GetValue(component);
			if (listObject == null)
			{
				listObject = Activator.CreateInstance(field.FieldType);
				field.SetValue(component, listObject);
			}
			int elementCount = 0;
			if (reader.GetIndentation() == depth)
			{
				ObjectDeserializer.PropertyData propertyData = reader.ReadProperty();
				elementCount = propertyData.IntegerValue;
			}
			IList elements = (IList)listObject;
			while (elements.Count > elementCount)
			{
				elements.RemoveAt(elements.Count - 1);
			}
			int elementPropertyIndex = 0;
			while (reader.GetIndentation() == depth)
			{
				ObjectDeserializer.PropertyData elementData = reader.ReadProperty();
				if (elementData.type == "Element")
				{
					int elementIndex = int.Parse(elementData.name);
					Type type = elements.GetType().GetGenericArguments()[0];
					if (type.IsValueType)
					{
						if (elementIndex > elements.Count)
						{
							elements.Add(ObjectDeserializer.GetDefaultValue(type));
							elementIndex -= elementIndex - elements.Count;
						}
						if (elementIndex < elements.Count)
						{
							elements[elementIndex] = ObjectDeserializer.ReadValueType(depth + 1, reader);
						}
						else
						{
							elements.Insert(elementIndex, ObjectDeserializer.ReadValueType(depth + 1, reader));
						}
					}
					else if (type.IsSubclassOf(typeof(UnityEngine.Object)))
					{
						reader.GetIndentation();
						elementData = reader.ReadProperty();
						UnityEngine.Object referencedObject = reader.GetReferencedObject(elementData.IntegerValue);
						if (referencedObject != null)
						{
							if (elements.Count <= elementIndex)
							{
								elements.Insert(elementIndex, referencedObject);
							}
							else
							{
								elements[elementIndex] = referencedObject;
							}
						}
					}
					else
					{
						reader.GetIndentation();
						elementData = reader.ReadProperty();
						if (elements.Count <= elementIndex)
						{
							elements.Insert(elementIndex, Activator.CreateInstance(type));
						}
						object element = elements[elementIndex];
						ObjectDeserializer.ReadGeneric(element, depth + 1, reader);
					}
				}
				elementPropertyIndex++;
			}
		}

		private static void PrintObjectInfo(object obj)
		{
			StringBuilder stringBuilder = new StringBuilder();
			PropertyInfo[] properties = obj.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (properties.Length < 1)
			{
				stringBuilder.Append("Object " + obj.ToString() + " doesn't have any properties");
			}
			else
			{
				stringBuilder.Append("Object " + obj.ToString() + " has properties:");
				foreach (PropertyInfo propertyInfo in properties)
				{
					stringBuilder.Append("\n\tObject property: " + propertyInfo.ToString());
				}
			}
			stringBuilder.Remove(0, stringBuilder.Length);
			FieldInfo[] fields = obj.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (fields.Length < 1)
			{
				stringBuilder.Append("Object " + obj.ToString() + " doesn't have any fields");
			}
			else
			{
				stringBuilder.Append("Object " + obj.ToString() + " has fields:");
				foreach (FieldInfo fieldInfo in fields)
				{
					stringBuilder.Append("\n\tObject field: " + fieldInfo.ToString());
				}
			}
			stringBuilder.Remove(0, stringBuilder.Length);
			MemberInfo[] members = obj.GetType().GetMembers(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (members.Length < 1)
			{
				stringBuilder.Append("Object " + obj.ToString() + " doesn't have any members");
			}
			else
			{
				stringBuilder.Append("Object " + obj.ToString() + " has members:");
				foreach (MemberInfo memberInfo in members)
				{
					stringBuilder.Append("\n\tObject member: " + memberInfo.ToString());
				}
			}
			stringBuilder.Remove(0, stringBuilder.Length);
			MethodInfo[] methods = obj.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (methods.Length < 1)
			{
				stringBuilder.Append("Object " + obj.ToString() + " doesn't have any methods");
			}
			else
			{
				stringBuilder.Append("Object " + obj.ToString() + " has methods");
				foreach (MethodInfo methodInfo in methods)
				{
					stringBuilder.Append("\n\tObject method: " + methodInfo.ToString());
				}
			}
		}

		private const string GameObjectType = "GameObject";

		private const string ComponentType = "Component";

		private const string IntegerType = "Integer";

		private const string FloatType = "Float";

		private const string StringType = "String";

		private const string BooleanType = "Boolean";

		private const string EnumType = "Enum";

		private const string Vector2Type = "Vector2";

		private const string Vector3Type = "Vector3";

		private const string QuaternionType = "Quaternion";

		private const string AnimationCurveType = "AnimationCurve";

		private const string ColorType = "Color";

		private const string RectType = "Rect";

		private const string BoundsType = "Bounds";

		private const string ObjectReferenceType = "ObjectReference";

		private const string GenericType = "Generic";

		private const string ArrayType = "Array";

		private const string ArrayElementType = "Element";

		private const string KeyframeType = "Keyframe";

		public class PropertyData
		{
			public PropertyData(string type, string name)
			{
				this.type = type;
				this.name = name;
			}

			public PropertyData(string type, string name, string value)
			{
				this.type = type;
				this.name = name;
				this.value = value;
			}

			public int IntegerValue
			{
				get
				{
					return int.Parse(value);
				}
			}

			public float FloatValue
			{
				get
				{
					return float.Parse(value, CultureInfo.InvariantCulture);
				}
			}

			public string StringValue
			{
				get
				{
					return value.Substring(1, value.Length - 2);
				}
			}

			public bool BoolValue
			{
				get
				{
					return value == "True";
				}
			}

			public string type;

			public string name;

			public string value;
		}

		public class ObjectReader
		{
			public ObjectReader(StreamReader reader, List<UnityEngine.Object> references)
			{
				m_reader = reader;
				m_references = references;
			}

			public UnityEngine.Object GetReferencedObject(int index)
			{
				if (m_references != null)
				{
					return m_references[index];
				}
				return null;
			}

			private string ReadLine()
			{
				m_indentationRead = false;
				return m_reader.ReadLine();
			}

			public ObjectDeserializer.PropertyData ReadProperty()
			{
				string line = ReadLine();
				string[] parts = line.Split(new char[]
				{
					' '
				});
				if (parts.Length == 2)
				{
					return new ObjectDeserializer.PropertyData(parts[0], parts[1]);
				}
				if (parts.Length == 4 && parts[2] == "=")
				{
					return new ObjectDeserializer.PropertyData(parts[0], parts[1], parts[3]);
				}
				if (parts.Length > 4)
				{
					string name = string.Empty;
					for (int i = 1; i < parts.Length; i++)
					{
						if (!(parts[i] != "="))
						{
							break;
						}
						if (i > 1)
						{
							name += " ";
						}
						name += parts[i];
					}
					return new ObjectDeserializer.PropertyData(parts[0], name, parts[parts.Length - 1]);
				}
				return null;
			}

			public ObjectDeserializer.PropertyData ReadTypeAndName()
			{
				string line = ReadLine();
				string[] parts = line.Split(Delimiters, 2);
				if (parts.Length == 2)
				{
					return new ObjectDeserializer.PropertyData(parts[0], parts[1]);
				}
				return null;
			}

			public int GetIndentation()
			{
				if (m_indentationRead)
				{
					return m_indentation;
				}
				int indentation = 0;
				while (m_reader.Peek() == 9)
				{
					indentation++;
					m_reader.Read();
				}
				m_indentation = indentation;
				m_indentationRead = true;
				return indentation;
			}

			private StreamReader m_reader;

			private int m_indentation;

			private bool m_indentationRead;

			private List<UnityEngine.Object> m_references;

			private readonly char[] Delimiters = new char[]
			{
				' '
			};
		}
	}
}
