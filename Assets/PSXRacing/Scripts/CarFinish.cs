using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// CAR FINISH 12-01 (the owner on PC90, the black HD coupe: "Same car, washed, is shiny while driving, but matte in
    /// garage viewer" and "Same car, in rain, is shiny on rear bumper, but matte hood/trunk lid with no water beads").
    /// Two LAB rows (Cars tab), each one static here, both live:
    ///   <see cref="StudioLights"/> (PSX_CARFINISH_STUDIO): the car viewers' stage (CarViewer.Studio) mirrors a lit
    ///     showroom - ceiling strip lights, a big overhead box and a ring of tall soft boxes round the stage, a lit
    ///     floor - instead of a black room with one box overhead and two thin strips behind the car, which a panel
    ///     seen from the viewer's camera hardly ever mirrored. C# only (the stage's generated panorama).
    ///   <see cref="SkyBeads"/> (PSX_CARFINISH_BEADS): each bead on the paint is a little lens that mirrors the world
    ///     round it through its own dome (PSX/CarPaint, _PSXCarFinishOff.x 0): on a panel that faces the sky its rim
    ///     shows the dark horizon and its crown the sky, so a bonnet, roof or boot lid under an overcast reads beaded
    ///     and wet instead of one flat grey (before, a bead there added the same grey sky the film already mirrored).
    ///     The wet film's mirror keeps its contrast over the bright sky as the dry clear coat's does.
    /// The shader reads 0 as NEW, so a shader whose global was never set draws the new look.
    /// </summary>
    public static class CarFinish
    {
        static readonly int OffId = Shader.PropertyToID("_PSXCarFinishOff");

        static bool Env(string n) => System.Environment.GetEnvironmentVariable(n) != "0";

        static bool studioLights = System.Environment.GetEnvironmentVariable("PSX_CARFINISH_STUDIO") == "1";   // default OLD: NOT MET (see HANDOFF CAR FINISH 12-01)
        static bool darkPaint = System.Environment.GetEnvironmentVariable("PSX_CARFINISH_DARKPAINT") == "1";
        static bool skyBeads = System.Environment.GetEnvironmentVariable("PSX_CARFINISH_BEADS") == "1";   // default OLD: beads met, the wet gloss under overcast not (HANDOFF)

        /// <summary>The viewers' stage mirrors a lit showroom (strip lights, soft boxes, a lit floor).</summary>
        public static bool StudioLights { get => studioLights; set { studioLights = value; Push(); } }
        /// <summary>Beads on every panel mirror the world through their own domes; the wet film keeps its contrast.</summary>
        public static bool SkyBeads { get => skyBeads; set { skyBeads = value; Push(); } }

        /// <summary>(follow-up) Dark paint is paint, not glass: a pane only above the belt on a face not flat to the sky.</summary>
        public static bool DarkPaint { get => darkPaint; set { darkPaint = value; Push(); } }

        public static void Push()
        {
            Shader.SetGlobalVector(OffId, new Vector4(skyBeads ? 0f : 1f, darkPaint ? 0f : 1f, 0f, 0f));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot() => Push();
    }
}
