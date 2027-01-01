namespace PSXRacing.LifeSim
{
    /// <summary>
    /// WHERE A PAGE'S CAR STANDS (envpacks-1224). The big turning car of the car pages stood on one black stage wherever it was; now the
    /// dealer's cars stand in his showroom, a car at the mechanic's on his floor and his own cars in his garage at home (CarViewer.Room.cs,
    /// EnvRoom). Everything else keeps the black stage: a private seller's car is in his yard, not in a showroom.
    /// </summary>
    public partial class LifeHomeScreen
    {
        CarViewer WithRooms(CarViewer v)
        {
            v.RoomFor = StageRoom;
            v.GarageHas = tool => S != null && (S.cars.Count > 0 || pickLanes == null) && Toolbox.Owned(S, tool);   // (WHAT ARE YOU DRIVING?: the garage of someone who starts; without a car later on his tools are there)
            v.ShopFor = () => S != null && !wizard && tab == "dyno" && DynoShop.There(S) ? Dyno.PlaceId : null;   // (QUEEN CITY DYNO, not DELMAR AUTO)
            return v;
        }

        OwnedCar roomCar;

        string StageRoom()
        {
            if (S == null || wizard) return null;
            switch (tab)
            {
                case "dealer": return "Showroom";
                case "viewing": return OnDealerLot() ? "Showroom" : null;
                // the dealer's website: the picture of a car of his was taken where it stands
                case "computer": return pcPlace == "dealer" ? "Showroom" : null;
                case "service":
                case "repairs":
                case "inspect":
                case "inspectfocus": return GapAtTrack ? null : HomeMenu.On ? RoomOf(GarageCar) : "Service";   // (life148: a paddock has no room)
                // the pages about one car: its figures, its paint, its parts and settings, its plate
                case "specs":
                case "paint":
                case "tune":
                case "setup":
                case "partgroup":
                case "enginepaths":
                case "partline":
                case "workorder":
                case "workcar":
                case "partfit":
                case "plate": return RoomOf(GarageCar);
                case "main": return RoomOf(S.ActiveCar);
                case "trunk":
                case "eventgap": return GapAtTrack ? null : RoomOf(S.ActiveCar);
                // the dyno: a shop floor like the mechanic's; before he goes there the car is where it is
                case "dyno": return DynoShop.There(S) ? "Service" : RoomOf(DynoShop.CarOf(S) ?? S.ActiveCar);
                // MY CARS and a car's own page: at home, or on the mechanic's floor while it is there
                // garage153: the page IS his garage, wherever the car is; the pages beside its things too (LifeHomeScreen.GarageRoom.cs)
                case "toolbox":
                case "wheels":
                case "parts":
                case "garagejack":
                case "garagegas": return GarageThingPage(tab) ? "Home" : null;
                case "garage": return GarageRoomPage(tab) ? "Home" : RoomOf(roomCar);
                case "carmenu":
                    return RoomOf(roomCar);
                // a call about a car: it stands where it is while they talk about it (LifeHomeScreen.PhoneTalk.cs)
                case "phone": return RoomOf(talkCar);
                // the ladder's rival waits where they all meet at night
                case "rivals": return "Garage";
            }
            return null;
        }

        /// <summary>
        /// Where one of his cars is: at home, on DELMAR AUTO's floor (left or towed there, in the workshop, or he is at the counter with it), or
        /// somewhere that has no room of its own - the dealer's yard, the spray booth, another mechanic - which keeps the black stage. The page
        /// of prices opened from home says "drive it there": then the picture must not have it there already.
        /// </summary>
        string RoomOf(OwnedCar car)
        {
            if (car == null) return null;
            var at = CarWhere.StandPlace(S, car);
            if (at == null)
            {
                var job = CarWhere.AwayJob(S, car);
                if (job != null) return job.venue == CarWhere.VenueMechanic ? "Service" : null;
                var here = CarWhere.HerePlace(S);
                if (here != null && CarWhere.CarAt(S, car, here)) at = here;
            }
            return at == null ? "Home" : at.id == CarWhere.DefaultPlaceId(CarWhere.VenueMechanic) ? "Service" : null;
        }
    }
}
