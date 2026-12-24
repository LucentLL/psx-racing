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
                case "inspectfocus": return CarAtShop() ? "Service" : null;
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

        /// <summary>The player is at the mechanic's counter with the car (or by taxi): the work is done there, not at home.</summary>
        bool CarAtShop() => tab == "service" || CarWhere.CounterRefusal(S, S.ActiveCar, CarWhere.VenueMechanic) == null;
    }
}
