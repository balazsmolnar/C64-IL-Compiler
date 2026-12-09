using C64Lib;

namespace Beaconfall;

// Beaconfall: on Vael, a slow-turning moon, a storm has put out the six
// beacons that hold up the colony's weather shield. Ilse Marrow flies her
// skimmer across the Glass Plains to carry power cores to them before the
// long night falls.
//
// Milestone 1: flying over the plain, with the horizon and ground markers.
class Program
{
    static void Main()
    {
        C64.Screen.SetBorderColor(Colors.Black);
        C64.Screen.SetScreenMode(ScreenMode.Bitmap);
        C64.Screen.SetBitmapColors(0x16);       // white lines on blue
        LineList.Init();
        View.Init();
        Structures.Init();
        Flight.Init();
        for (;;)
        {
            Flight.Step();
            View.Draw();
        }
    }
}
