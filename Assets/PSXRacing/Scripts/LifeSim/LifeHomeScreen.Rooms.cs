namespace PSXRacing.LifeSim
{
    /// <summary>
    /// WHERE A PAGE'S CAR STANDS (envpacks-1224). The big turning car of the car pages stood on one black stage wherever it was; now the
    /// dealer's cars stand in his showroom and a car at the mechanic's on his floor (CarViewer.Room.cs, EnvRoom). Everything else
    /// keeps the black stage: a private seller's car is in his yard, not in a showroom.
    /// </summary>
    public partial class LifeHomeScreen
    {
        CarViewer WithRooms(CarViewer v)
        {
            v.RoomFor = StageRoom;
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
                case "inspectfocus": return CarAtShop() ? "Service" : CarWhere.Away(S, WorkCar) ? null : "Home";
                // MY CARS and a car's own page: at home, or on the mechanic's floor while it is there
                case "garage":
                case "carmenu":
                    if (roomCar == null) return null;
                    int v = CarWhere.Away(S, roomCar) ? CarWhere.StandVenue(S, roomCar) : 0;
                    return v == CarWhere.VenueMechanic ? "Service" : CarWhere.Away(S, roomCar) ? null : "Home";
                // the ladder's rival waits where they all meet at night
                case "rivals": return "Garage";
            }
            return null;
        }

        /// <summary>The car these pages are about: the one on the stage, else the one he drives.</summary>
        OwnedCar WorkCar => roomCar ?? S.ActiveCar;

        /// <summary>The car stands at the mechanic's (he may be there with it, or have had it towed). The page of prices opened from home
        /// says "drive it there": then the picture must not have it there already.</summary>
        bool CarAtShop() => CarWhere.StandVenue(S, WorkCar) == CarWhere.VenueMechanic || CarWhere.CounterRefusal(S, WorkCar, CarWhere.VenueMechanic) == null;
    }
}
