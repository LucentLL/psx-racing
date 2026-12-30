using System.Collections.Generic;

namespace PSXRacing
{
    /// <summary>
    /// WHICH LAB ROWS BELONG TOGETHER: the page titles of a LAB tab (WORLD has over a hundred rows), in page order.
    /// A new row needs no entry: it goes with the row registered before it, so nothing is ever left out.
    /// Names are short: they stand between PREVIOUS and NEXT with the page's number.
    /// </summary>
    public static class LabThemes
    {
        static readonly (LabGroup group, string name, string ids)[] Table =
        {
            (LabGroup.Rain, "GLASS", "rainglass1 rainglass2 softruns wiperglow cabinmask"),
            (LabGroup.Rain, "RAIN AND ROAD", "rain2 rainrule spray2 dampeven farkeep"),

            (LabGroup.Lights, "NIGHT", "lightlook nopop night3 night4 lightwalls roadeven citylamps3 signalheads jhalos"),
            (LabGroup.Lights, "HEADLIGHTS", "beamedges retroreflect leafbeam groundbeam"),
            (LabGroup.Lights, "WET AND GLASS", "wetspecocc wetssr2 lampglints glowround"),

            (LabGroup.World, "ROAD SURFACE", "asphalt asphalt_ages asphalt_vary trackroadhd roaduv2 roadsurface stepfix jlevel"),
            (LabGroup.World, "ROAD LINES", "jpaint jthru linefix jointfix fanthru forkgore forklines forks2 baymarks"),
            (LabGroup.World, "JUNCTIONS", "mergefix islandsolid surfjoin baylanes smoothcurb goresplit laneclip"),
            (LabGroup.World, "MEDIANS, WALLS", "medianruns baymedian barfix barfixbeams noisewalls noisewallpanels timberuv"),
            (LabGroup.World, "BRIDGES, RAIL", "bridgefix decks deckrooms bridgeshade cityrail railfix railgrade"),
            (LabGroup.World, "TUNNELS", "tunnellamps tunnellights easehandback tunnel2 tunnel3 tunnel3b portalgaps tunnelexact"),
            (LabGroup.World, "GROUND, LOTS", "surveywalks surveylots cityground lotfix groundfix cityfloors cityfloorsdrawn roadsideuv2"),
            (LabGroup.World, "ROCK", "bankfit banksolid rockshade rocktile groundsky"),
            (LabGroup.World, "TREES", "conifers beechpainted citycardtrees citywoods foliagelook foliagecity leaflight trunkline forestreach treeslight farforest2 farcrownwhole"),
            (LabGroup.World, "FALL, LEAVES", "fall2 woodseye duskleaves treecalm woodfloor roadleaves leafcut leafsteep leafsize"),
            (LabGroup.World, "GRASS", "realverge mediangrass citylawn stagegrass lawnlow lawnblades"),
            (LabGroup.World, "SNOW", "flakes snowsun snowroad snowbank snowsteep snowhd snownear snowfloor snowcover snowall snowtrees snowtown"),
            (LabGroup.World, "WATER, COAST", "waterphys watermirror seahd cityflow riverwhite farcut beachshore beachdunes"),
            (LabGroup.World, "SKY, WEATHER", "weatherlayers showers cloudedge cloudcalm cloudwhite moon2 farhaze2"),
            (LabGroup.World, "PLACES, RACES", "lurevideo stagetown2 stagetown3 nofences maparrow gatefade raceflow dragstrip dyno"),
            (LabGroup.World, "SPEED, PICTURE", "fasterdraw propview hudsteady aotrue aosmooth"),

            (LabGroup.Cars, "BODY, DAMAGE", "carsown carparts carpartspreview realengines undercar inspectpicture standinengine knockover dmgsides carcontact contactground"),
            (LabGroup.Cars, "PAINT", "paintcoat paintedge paintrefl cardots platedots carseen"),
            (LabGroup.Cars, "REFLECTIONS", "reflbudget facesfast facepose lampstreak glasssky glasssun"),
            (LabGroup.Cars, "COCKPIT, ROOMS", "carrooms mirrorsfast mirrorsharp gauges dashlamps cockpitblur cockpithud cabindots cabprint pizzacamfoot"),
            (LabGroup.Cars, "LAMPS", "brakelamphold lampmapmip0 taillampaim twotaillamps platelamps"),
            (LabGroup.Cars, "RAIN, SNOW", "cardrops2 carbeads carsnow carsnowlamp"),
            (LabGroup.Cars, "DRIVING, SOUND", "nolaunch freeroamkeeps tyresqueal tyresmoke bodyweight launchrevs soundnative packsounds menusounds"),

            (LabGroup.Traffic, "LANES", "onewayhold trafficlanesfit trafficlanedrop trafficnosein trafficbends trafficlanecorners traffickerb trafficservocap trafficstance"),
            (LabGroup.Traffic, "STOPS, KNOCKS", "trafficgapstanding trafficseestanding trafficroundwreck trafficknockbytouch trafficsoftknock hitsunderroad trafficsweep"),
            (LabGroup.Traffic, "RIVALS", "airacingturns turnsahead aiplancap aishutbrake junctionwait rivalsroundstopped rivalsofftails packfilein rivalsweep"),
            (LabGroup.Traffic, "RACE, FINISH", "rulerhold finishrunout finishdriveon"),

            (LabGroup.Tapes, "CAMCORDER", "camcorder steadyhands cammic camgain camclearview replaydamage tapes tapeflex montage"),
            (LabGroup.Tapes, "HOUSE, PC", "homemenu deskmenus inspectbench dealerpics pcmodel pcsites pcdesk pcsounds pcroom deskset footage shoppc relations eventgap"),
        };

        static Dictionary<string, int> byId;

        /// <summary>The rows of one tab in page order, each with its page's title.</summary>
        public static List<KeyValuePair<LabRow, string>> Order(LabGroup g, IList<LabRow> rows)
        {
            if (byId == null)
            {
                byId = new Dictionary<string, int>();
                for (int i = 0; i < Table.Length; i++)
                    foreach (var id in Table[i].ids.Split(' ')) byId[id] = i;
            }
            int first = 0;
            while (first < Table.Length && Table[first].group != g) first++;
            var at = new List<KeyValuePair<int, LabRow>>();
            int theme = first;
            foreach (var r in rows)
            {
                if (byId.TryGetValue(r.id, out int t) && Table[t].group == g) theme = t;
                at.Add(new KeyValuePair<int, LabRow>(theme, r));
            }
            var done = new List<KeyValuePair<LabRow, string>>();
            for (int i = 0; i < Table.Length; i++)
                foreach (var kv in at)
                    if (kv.Key == i) done.Add(new KeyValuePair<LabRow, string>(kv.Value, Table[i].name));
            return done;
        }

        /// <summary>Every page title (the self-test measures them).</summary>
        public static IEnumerable<string> Names { get { foreach (var t in Table) yield return t.name; } }
    }
}
