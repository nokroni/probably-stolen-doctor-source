namespace ProbablyStolenDoctor.Host
{
    internal sealed class CriticalDevice
    {
        internal readonly string Id, Name, Description;
        internal readonly int Tier, Price;
        internal readonly double Cost;
        internal readonly bool OwnCell;
        private CriticalDevice(string id, string name, string description, int tier, int price, double cost, bool ownCell)
        { Id=id; Name=name; Description=description; Tier=tier; Price=price; Cost=cost; OwnCell=ownCell; }

        internal static readonly CriticalDevice[] All = {
            new CriticalDevice("doctor_ecg_cart", "12-lead recorder", "Fit to the rack and connect the chest leads. Runs on monitor power.", 2, 165, 1, false),
            new CriticalDevice("doctor_art_line", "Arterial transducer", "Zero the line to follow pressure between cuff readings. Runs on monitor power.", 2, 115, 1, false),
            new CriticalDevice("doctor_infusion_pump", "Infusion pump", "Meters a sealed fluid pack through a fitted line. Takes one Energy Cell.", 2, 155, 2, true),
            new CriticalDevice("doctor_ventilator", "Transport ventilator", "Supports breathing and shows exhaled CO₂ on the M4. Takes one Energy Cell.", 3, 340, 3, true),
            new CriticalDevice("doctor_blood_station", "Blood station", "Checks and delivers a compatible blood bag. Takes one Energy Cell.", 3, 195, 2, true),
            new CriticalDevice("doctor_ultrasound", "Portable ultrasound", "Scan an examined site for a concealed source. Takes one Energy Cell.", 3, 295, 1, true),
            new CriticalDevice("doctor_surgery_core", "Automatic surgery core", "Carries out a selected repair while you monitor the patient. Takes one Energy Cell.", 3, 920, 4, true),
            new CriticalDevice("doctor_microsurgery_cradle", "Microscope cradle", "Fit beside the powered surgery core. Seats viable tissue with a sterile coupler.", 4, 420, 4, false),
            new CriticalDevice("doctor_bedside_lab", "Bedside lab", "Checks recovery samples at the bed. Takes one Energy Cell.", 3, 225, 1, true),
            new CriticalDevice("doctor_second_bed", "Recovery cot", "Reserves an attendant for monitored recovery.", 3, 490, 0, false),
            new CriticalDevice("doctor_immune_regulator", "Immune Regulation Module", "Calibrates the Sentinel implant", 4, 1850, 0, false),
            new CriticalDevice(DoctorKit.Compressor, "Chest compressor", "Fits at the chest for powered compressions. Keep an Energy Cell or a live medical power hub on the rack.", 3, 390, 1, true),
            new CriticalDevice(DoctorKit.PowerHub, "Medical power hub", "Powers the rack from four sockets. A Hypertech cell covers draws within its output rating. For larger draws the hub shares the load across charged cells or uses one Current Converter.", 4, 550, 0, true),
            new CriticalDevice("doctor_ecmo", "ECMO console", "Extracorporeal oxygen and circulation support. Fit to the clinic rack.", 4, 680, 1, true)
        };
        internal static bool HasCell(string id)
        {
            foreach (var device in All) if (device.Id == id) return device.OwnCell;
            return false;
        }
    }
}
