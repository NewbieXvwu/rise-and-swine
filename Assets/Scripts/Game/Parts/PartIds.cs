using RiseAndSwine.Modding;

namespace RiseAndSwine.Parts
{
	/// <summary>
	/// The resource IDs of the game's own parts, for code to compare with
	/// (<c>part.Id == PartIds.Balloon</c>). Each is read from
	/// <see cref="LegacyPartIds" />, so the two cannot disagree. A field is
	/// named after its enum member, except that the code style writes
	/// <c>TNT</c> as <see cref="Tnt" />.
	/// </summary>
	public static class PartIds
	{
		public static readonly ResourceId Balloon = LegacyPartIds.ToId(LegacyPartType.Balloon);
		public static readonly ResourceId Balloons2 = LegacyPartIds.ToId(LegacyPartType.Balloons2);
		public static readonly ResourceId Balloons3 = LegacyPartIds.ToId(LegacyPartType.Balloons3);
		public static readonly ResourceId Fan = LegacyPartIds.ToId(LegacyPartType.Fan);
		public static readonly ResourceId WoodenFrame = LegacyPartIds.ToId(LegacyPartType.WoodenFrame);
		public static readonly ResourceId Bellows = LegacyPartIds.ToId(LegacyPartType.Bellows);
		public static readonly ResourceId CartWheel = LegacyPartIds.ToId(LegacyPartType.CartWheel);
		public static readonly ResourceId Basket = LegacyPartIds.ToId(LegacyPartType.Basket);
		public static readonly ResourceId Sandbag = LegacyPartIds.ToId(LegacyPartType.Sandbag);
		public static readonly ResourceId Pig = LegacyPartIds.ToId(LegacyPartType.Pig);
		public static readonly ResourceId Sandbag2 = LegacyPartIds.ToId(LegacyPartType.Sandbag2);
		public static readonly ResourceId Sandbag3 = LegacyPartIds.ToId(LegacyPartType.Sandbag3);
		public static readonly ResourceId Propeller = LegacyPartIds.ToId(LegacyPartType.Propeller);
		public static readonly ResourceId Wings = LegacyPartIds.ToId(LegacyPartType.Wings);
		public static readonly ResourceId Tailplane = LegacyPartIds.ToId(LegacyPartType.Tailplane);
		public static readonly ResourceId Engine = LegacyPartIds.ToId(LegacyPartType.Engine);
		public static readonly ResourceId Rocket = LegacyPartIds.ToId(LegacyPartType.Rocket);
		public static readonly ResourceId MetalFrame = LegacyPartIds.ToId(LegacyPartType.MetalFrame);
		public static readonly ResourceId SmallWheel = LegacyPartIds.ToId(LegacyPartType.SmallWheel);
		public static readonly ResourceId MetalWing = LegacyPartIds.ToId(LegacyPartType.MetalWing);
		public static readonly ResourceId MetalTail = LegacyPartIds.ToId(LegacyPartType.MetalTail);
		public static readonly ResourceId Rotor = LegacyPartIds.ToId(LegacyPartType.Rotor);
		public static readonly ResourceId MotorWheel = LegacyPartIds.ToId(LegacyPartType.MotorWheel);
		public static readonly ResourceId Tnt = LegacyPartIds.ToId(LegacyPartType.TNT);
		public static readonly ResourceId EngineSmall = LegacyPartIds.ToId(LegacyPartType.EngineSmall);
		public static readonly ResourceId EngineBig = LegacyPartIds.ToId(LegacyPartType.EngineBig);
		public static readonly ResourceId NormalWheel = LegacyPartIds.ToId(LegacyPartType.NormalWheel);
		public static readonly ResourceId Spring = LegacyPartIds.ToId(LegacyPartType.Spring);
		public static readonly ResourceId Umbrella = LegacyPartIds.ToId(LegacyPartType.Umbrella);
		public static readonly ResourceId Rope = LegacyPartIds.ToId(LegacyPartType.Rope);
		public static readonly ResourceId CokeBottle = LegacyPartIds.ToId(LegacyPartType.CokeBottle);
		public static readonly ResourceId KingPig = LegacyPartIds.ToId(LegacyPartType.KingPig);
		public static readonly ResourceId RedRocket = LegacyPartIds.ToId(LegacyPartType.RedRocket);
		public static readonly ResourceId SodaBottle = LegacyPartIds.ToId(LegacyPartType.SodaBottle);
		public static readonly ResourceId PoweredUmbrella = LegacyPartIds.ToId(LegacyPartType.PoweredUmbrella);
		public static readonly ResourceId Egg = LegacyPartIds.ToId(LegacyPartType.Egg);
		public static readonly ResourceId JetEngine = LegacyPartIds.ToId(LegacyPartType.JetEngine);
		public static readonly ResourceId ObsoleteWheel = LegacyPartIds.ToId(LegacyPartType.ObsoleteWheel);
		public static readonly ResourceId SpringBoxingGlove = LegacyPartIds.ToId(LegacyPartType.SpringBoxingGlove);
		public static readonly ResourceId StickyWheel = LegacyPartIds.ToId(LegacyPartType.StickyWheel);
		public static readonly ResourceId GrapplingHook = LegacyPartIds.ToId(LegacyPartType.GrapplingHook);
		public static readonly ResourceId Pumpkin = LegacyPartIds.ToId(LegacyPartType.Pumpkin);
		public static readonly ResourceId Kicker = LegacyPartIds.ToId(LegacyPartType.Kicker);
		public static readonly ResourceId Gearbox = LegacyPartIds.ToId(LegacyPartType.Gearbox);
		public static readonly ResourceId GoldenPig = LegacyPartIds.ToId(LegacyPartType.GoldenPig);
		public static readonly ResourceId PointLight = LegacyPartIds.ToId(LegacyPartType.PointLight);
		public static readonly ResourceId SpotLight = LegacyPartIds.ToId(LegacyPartType.SpotLight);
		public static readonly ResourceId TimeBomb = LegacyPartIds.ToId(LegacyPartType.TimeBomb);
	}
}
