using SPath = System.Windows.Shapes.Path;
#if !MAC
using System.Windows.Data;
#endif
using System.Windows.Shapes;

namespace Scrapbook.UI;

/// <summary>24×24 line icons (round caps). Keys starting with "f:" are drawn filled.</summary>
public static class Icons
{
    static readonly Dictionary<string, string> D = new()
    {
        ["note"] = "M15,3 H6 A2,2 0 0 0 4,5 V19 A2,2 0 0 0 6,21 H18 A2,2 0 0 0 20,19 V8 Z M15,3 V8 H20 M8,13 H16 M8,17 H13",
        ["sticky"] = "M16,3 H5 A2,2 0 0 0 3,5 V19 A2,2 0 0 0 5,21 H14 L21,14 V5 A2,2 0 0 0 19,3 Z M14,21 V16 A2,2 0 0 1 16,14 H21",
        ["list"] = "M3,6 L4.5,7.5 L7,5 M3,12 L4.5,13.5 L7,11 M3,18 L4.5,19.5 L7,17 M11,6 H21 M11,12 H21 M11,18 H21",
        ["image"] = "M5,3 H19 A2,2 0 0 1 21,5 V19 A2,2 0 0 1 19,21 H5 A2,2 0 0 1 3,19 V5 A2,2 0 0 1 5,3 Z M21,15 L16,10 L5,21 M10.5,8.5 A1.5,1.5 0 1 1 7.5,8.5 A1.5,1.5 0 1 1 10.5,8.5 Z",
        ["mic"] = "M12,2 A3,3 0 0 0 9,5 V12 A3,3 0 0 0 15,12 V5 A3,3 0 0 0 12,2 Z M19,10 V12 A7,7 0 0 1 5,12 V10 M12,19 V22 M8,22 H16",
        ["link"] = "M10,13 A5,5 0 0 0 17.54,13.54 L20.54,10.54 A5,5 0 0 0 13.47,3.47 L11.75,5.18 M14,11 A5,5 0 0 0 6.46,10.46 L3.46,13.46 A5,5 0 0 0 10.53,20.53 L12.24,18.82",
        ["file"] = "M15,2 H6 A2,2 0 0 0 4,4 V20 A2,2 0 0 0 6,22 H18 A2,2 0 0 0 20,20 V7 Z M14,2 V6 A2,2 0 0 0 16,8 H20",
        ["video"] = "M3,6 H15 A2,2 0 0 1 17,8 V16 A2,2 0 0 1 15,18 H3 A2,2 0 0 1 1,16 V8 A2,2 0 0 1 3,6 Z M17,10.5 L23,7 V17 L17,13.5",
        ["write"] = "M4,6 H20 M4,12 H20 M4,18 H11 M17,15 V22 M15.2,15 H18.8 M15.2,22 H18.8",
        ["heading"] = "M6,4 V20 M18,4 V20 M6,12 H18 M4,4 H8 M16,4 H20 M4,20 H8 M16,20 H20",
        ["frame"] = "M3,7 V5 A2,2 0 0 1 5,3 H7 M17,3 H19 A2,2 0 0 1 21,5 V7 M21,17 V19 A2,2 0 0 1 19,21 H17 M7,21 H5 A2,2 0 0 1 3,19 V17 M11,3 H13 M11,21 H13 M3,11 V13 M21,11 V13",
        ["pen"] = "M21.17,6.81 A2.82,2.82 0 0 0 17.19,2.83 L3.84,16.17 A2,2 0 0 0 3.34,17 L2.02,21.35 A0.5,0.5 0 0 0 2.64,21.97 L7,20.66 A2,2 0 0 0 7.83,20.16 Z M15,5 L19,9",
        ["marker"] = "M9,11 L3,17 V20 H12 L15,17 M22,12 L17.4,16.6 A2,2 0 0 1 14.6,16.6 L9.4,11.4 A2,2 0 0 1 9.4,8.6 L14,4",
        ["eraser"] = "M7,21 L2.7,16.7 A2.4,2.4 0 0 1 2.7,13.3 L12.3,3.7 A2.4,2.4 0 0 1 15.7,3.7 L21.3,9.3 A2.4,2.4 0 0 1 21.3,12.7 L13,21 Z M22,21 H7 M5,11 L14,20",
        ["arrow"] = "M5,19 L19,5 M10,5 H19 V14",
        ["cursor"] = "M4,4 L10.5,20 L13,13 L20,10.5 Z",
        ["hand"] = "M18,11 V6 A2,2 0 0 0 14,6 M14,10 V4 A2,2 0 0 0 10,4 V6 M10,10.5 V6 A2,2 0 0 0 6,6 V14 M18,8 A2,2 0 1 1 22,8 V14 A8,8 0 0 1 14,22 H12 C9.2,22 7.5,21.1 6,19.6 L2.4,16 A2,2 0 0 1 5.2,13.2 L7,15",
        ["star"] = "M12,2 L15.09,8.26 L22,9.27 L17,14.14 L18.18,21.02 L12,17.77 L5.82,21.02 L7,14.14 L2,9.27 L8.91,8.26 Z",
        ["tag"] = "M12.6,2.6 A2,2 0 0 0 11.2,2 H4 A2,2 0 0 0 2,4 V11.2 A2,2 0 0 0 2.6,12.6 L11.3,21.3 A2.4,2.4 0 0 0 14.7,21.3 L21.3,14.7 A2.4,2.4 0 0 0 21.3,11.3 Z M8,7.5 A0.5,0.5 0 1 1 7,7.5 A0.5,0.5 0 1 1 8,7.5 Z",
        ["lock"] = "M5,11 H19 A2,2 0 0 1 21,13 V20 A2,2 0 0 1 19,22 H5 A2,2 0 0 1 3,20 V13 A2,2 0 0 1 5,11 Z M7,11 V7 A5,5 0 0 1 17,7 V11",
        ["unlock"] = "M5,11 H19 A2,2 0 0 1 21,13 V20 A2,2 0 0 1 19,22 H5 A2,2 0 0 1 3,20 V13 A2,2 0 0 1 5,11 Z M7,11 V7 A5,5 0 0 1 16.9,6",
        ["copy"] = "M10,8 H18 A2,2 0 0 1 20,10 V18 A2,2 0 0 1 18,20 H10 A2,2 0 0 1 8,18 V10 A2,2 0 0 1 10,8 Z M4,16 V6 A2,2 0 0 1 6,4 H16",
        ["trash"] = "M3,6 H21 M19,6 V20 A2,2 0 0 1 17,22 H7 A2,2 0 0 1 5,20 V6 M8,6 V4 A2,2 0 0 1 10,2 H14 A2,2 0 0 1 16,4 V6 M10,11 V17 M14,11 V17",
        ["more"] = "M5,12 H5.01 M12,12 H12.01 M19,12 H19.01",
        ["undo"] = "M9,14 L4,9 L9,4 M4,9 H14.5 A5.5,5.5 0 0 1 14.5,20 H11",
        ["redo"] = "M15,14 L20,9 L15,4 M20,9 H9.5 A5.5,5.5 0 0 0 9.5,20 H13",
        ["search"] = "M11,4 A7,7 0 1 1 11,18 A7,7 0 1 1 11,4 Z M21,21 L16,16",
        ["plus"] = "M12,5 V19 M5,12 H19",
        ["close"] = "M18,6 L6,18 M6,6 L18,18",
        ["check"] = "M20,6 L9,17 L4,12",
        ["f:play"] = "M7,4.5 V19.5 A1,1 0 0 0 8.5,20.4 L20,13 A1.2,1.2 0 0 0 20,11 L8.5,3.6 A1,1 0 0 0 7,4.5 Z",
        ["f:pause"] = "M6,4 H10 V20 H6 Z M14,4 H18 V20 H14 Z",
        ["f:stop"] = "M6,6 H18 V18 H6 Z",
        ["f:rec"] = "M12,5 A7,7 0 1 1 12,19 A7,7 0 1 1 12,5 Z",
        ["folder"] = "M20,20 A2,2 0 0 0 22,18 V8 A2,2 0 0 0 20,6 H12.1 A2,2 0 0 1 10.4,5.1 L9.6,3.9 A2,2 0 0 0 7.9,3 H4 A2,2 0 0 0 2,5 V18 A2,2 0 0 0 4,20 Z",
        ["external"] = "M15,3 H21 V9 M10,14 L21,3 M18,13 V19 A2,2 0 0 1 16,21 H5 A2,2 0 0 1 3,19 V8 A2,2 0 0 1 5,6 H11",
        ["eye"] = "M2,12 C4.5,7 8,5 12,5 C16,5 19.5,7 22,12 C19.5,17 16,19 12,19 C8,19 4.5,17 2,12 Z M15,12 A3,3 0 1 1 9,12 A3,3 0 1 1 15,12 Z",
        ["calendar"] = "M5,4 H19 A2,2 0 0 1 21,6 V20 A2,2 0 0 1 19,22 H5 A2,2 0 0 1 3,20 V6 A2,2 0 0 1 5,4 Z M16,2 V6 M8,2 V6 M3,10 H21",
        ["today"] = "M5,4 H19 A2,2 0 0 1 21,6 V20 A2,2 0 0 1 19,22 H5 A2,2 0 0 1 3,20 V6 A2,2 0 0 1 5,4 Z M16,2 V6 M8,2 V6 M3,10 H21 M12,14 H12.01 M12,18 H12.01",
        ["cloud"] = "M17.5,19 H9 A7,7 0 1 1 15.71,10 H17.5 A4.5,4.5 0 1 1 17.5,19 Z",
        ["bulb"] = "M9,18 H15 M10,22 H14 M12,2 A7,7 0 0 0 8,14.7 C8.6,15.2 9,15.9 9,16.7 V17 H15 V16.7 C15,15.9 15.4,15.2 16,14.7 A7,7 0 0 0 12,2 Z",
        ["film"] = "M5,3 H19 A2,2 0 0 1 21,5 V19 A2,2 0 0 1 19,21 H5 A2,2 0 0 1 3,19 V5 A2,2 0 0 1 5,3 Z M7,3 V21 M17,3 V21 M3,7.5 H7 M3,12 H21 M3,16.5 H7 M17,7.5 H21 M17,16.5 H21",
        ["book"] = "M4,19.5 A2.5,2.5 0 0 1 6.5,17 H20 V3 H6.5 A2.5,2.5 0 0 0 4,5.5 Z M4,19.5 A2.5,2.5 0 0 0 6.5,22 H20 V17",
        ["heart"] = "M20.8,5.6 A5,5 0 0 0 13.7,5.6 L12,7.3 L10.3,5.6 A5,5 0 0 0 3.2,12.7 L12,21.5 L20.8,12.7 A5,5 0 0 0 20.8,5.6 Z",
        ["music"] = "M9,18 V5 L21,3 V16 M9,18 A3,3 0 1 1 3,18 A3,3 0 1 1 9,18 Z M21,16 A3,3 0 1 1 15,16 A3,3 0 1 1 21,16 Z",
        ["chat"] = "M7.9,20 A9,9 0 1 0 4,16.1 L2,22 Z",
        ["home"] = "M3,11 L12,3 L21,11 M5,10 V20 H19 V10 M10,20 V14 H14 V20",
        ["work"] = "M4,7 H20 A2,2 0 0 1 22,9 V19 A2,2 0 0 1 20,21 H4 A2,2 0 0 1 2,19 V9 A2,2 0 0 1 4,7 Z M16,7 V5 A2,2 0 0 0 14,3 H10 A2,2 0 0 0 8,5 V7 M2,13 H22",
        ["plane"] = "M17.8,19.2 L16,11 L19.5,7.5 C21,6 21.5,4 21,3 C20,2.5 18,3 16.5,4.5 L13,8 L4.8,6.2 C4.3,6.1 3.9,6.3 3.7,6.7 L3.4,7.2 C3.2,7.7 3.3,8.2 3.7,8.5 L9,12 L7,15 H4 L3,16 L6,18 L8,21 L9,20 V17 L12,15 L15.5,20.3 C15.8,20.7 16.3,20.8 16.8,20.6 L17.3,20.4 C17.7,20.1 17.9,19.7 17.8,19.2 Z",
        ["cart"] = "M9,20 A1,1 0 1 1 9,20.01 M18,20 A1,1 0 1 1 18,20.01 M2,3 H5 L7.7,15.4 A2,2 0 0 0 9.7,17 H17.3 A2,2 0 0 0 19.3,15.5 L21,8 H6",
        ["game"] = "M7,6 H17 A5,5 0 0 1 17,18 H7 A5,5 0 0 1 7,6 Z M6,12 H10 M8,10 V14 M15,11 H15.01 M18,13 H18.01",
        ["leaf"] = "M11,20 A7,7 0 0 1 4,13 C4,7 9,3 20,3 C20,14 16,20 11,20 Z M4,21 C8,15 12,12 16,10",
#if MAC   // two sliders: at this size the wheel looks like a sun
        ["gear"] = "M4,7 H13 M17,7 H20 M17,7 A2,2 0 1 1 13,7 A2,2 0 1 1 17,7 M4,17 H7 M11,17 H20 M11,17 A2,2 0 1 1 7,17 A2,2 0 1 1 11,17",
#else
        ["gear"] = "M12,8 A4,4 0 1 1 12,16 A4,4 0 1 1 12,8 Z M12,2 V5 M12,19 V22 M4.9,4.9 L7,7 M17,17 L19.1,19.1 M2,12 H5 M19,12 H22 M4.9,19.1 L7,17 M17,7 L19.1,4.9",
#endif
        ["palette"] = "M12,22 A10,10 0 1 1 22,12 C22,14 20.5,15 19,15 H16.5 A2,2 0 0 0 15,18.4 C15.4,19 15.5,19.5 15.5,20 A2,2 0 0 1 12,22 Z M8.5,10.5 A1,1 0 1 1 6.5,10.5 A1,1 0 1 1 8.5,10.5 Z M12.5,7 A1,1 0 1 1 10.5,7 A1,1 0 1 1 12.5,7 Z M17.5,10.5 A1,1 0 1 1 15.5,10.5 A1,1 0 1 1 17.5,10.5 Z",
        ["fit"] = "M15,3 H21 V9 M9,21 H3 V15 M21,3 L14,10 M3,21 L10,14",
        ["zoomin"] = "M11,4 A7,7 0 1 1 11,18 A7,7 0 1 1 11,4 Z M21,21 L16,16 M11,8 V14 M8,11 H14",
        ["zoomout"] = "M11,4 A7,7 0 1 1 11,18 A7,7 0 1 1 11,4 Z M21,21 L16,16 M8,11 H14",
        ["sparkle"] = "M12,3 L13.9,8.1 L19,10 L13.9,11.9 L12,17 L10.1,11.9 L5,10 L10.1,8.1 Z M19,15 L19.8,17.2 L22,18 L19.8,18.8 L19,21 L18.2,18.8 L16,18 L18.2,17.2 Z",
        ["arrange"] = "M4,4 H10 V10 H4 Z M14,4 H20 V10 H14 Z M4,14 H10 V20 H4 Z M14,14 H20 V20 H14 Z",
        ["scatter"] = "M4,6 L9,4 L10.5,9 L5.5,11 Z M14,3 H20 V9 H14 Z M12,14 L18,13 L19,19 L13,20 Z M3,15 H8 V20 H3 Z",
        ["front"] = "M8,8 H20 V20 H8 Z M4,16 V4 H16",
        ["backz"] = "M4,4 H16 V16 H4 Z M20,8 V20 H8",
        ["bold"] = "M6,12 H15 A4,4 0 0 1 15,20 H6 V4 H14 A4,4 0 0 1 14,12",
        ["italic"] = "M19,4 H10 M14,20 H5 M15,4 L9,20",
        ["underline"] = "M6,4 V10 A6,6 0 0 0 18,10 V4 M4,21 H20",
        ["strike"] = "M16,4 H9 A3,3 0 0 0 9,10 H15 A3,3 0 0 1 15,16 H6 M4,12 H20",
        ["bullets"] = "M9,6 H21 M9,12 H21 M9,18 H21 M4,6 H4.01 M4,12 H4.01 M4,18 H4.01",
        ["numbers"] = "M10,6 H21 M10,12 H21 M10,18 H21 M4,6 H5 V10 M4,10 H6 M6,18 H4 C4,17 6,16 6,15 A1,1 0 0 0 4,15",
        ["textcolor"] = "M4,20 H20 M6,16 L12,4 L18,16 M8.5,11 H15.5",
        ["highlight"] = "M9,11 L3,17 V20 H12 L15,17 M22,12 L17.4,16.6 A2,2 0 0 1 14.6,16.6 L9.4,11.4 A2,2 0 0 1 9.4,8.6 L14,4",
        ["textsmaller"] = "M3,7 V4 H13 V7 M8,4 V20 M6,20 H10 M15,16 H21",
        ["textbigger"] = "M3,7 V4 H13 V7 M8,4 V20 M6,20 H10 M15,16 H21 M18,13 V19",
        ["textsize"] = "M3,7 V4 H13 V7 M8,4 V20 M6,20 H10 M15,13 V11 H21 V13 M18,11 V20 M16.5,20 H19.5",
        ["chevdown"] = "M6,9 L12,15 L18,9",
        ["chevright"] = "M9,6 L15,12 L9,18",
        ["chevleft"] = "M15,6 L9,12 L15,18",
        ["page"] = "M14,2 H6 A2,2 0 0 0 4,4 V20 A2,2 0 0 0 6,22 H18 A2,2 0 0 0 20,20 V8 Z M14,2 V8 H20",
        ["refresh"] = "M21,12 A9,9 0 1 1 12,3 C14.52,3 16.93,4 18.74,5.74 L21,8 M21,3 V8 H16",
        ["export"] = "M12,15 V3 M7,8 L12,3 L17,8 M21,15 V19 A2,2 0 0 1 19,21 H5 A2,2 0 0 1 3,19 V15",
        ["import"] = "M12,3 V15 M7,10 L12,15 L17,10 M21,15 V19 A2,2 0 0 1 19,21 H5 A2,2 0 0 1 3,19 V15",
        ["map"] = "M3,6 L9,3 L15,6 L21,3 V18 L15,21 L9,18 L3,21 Z M9,3 V18 M15,6 V21",
        ["help"] = "M12,3 A9,9 0 1 1 12,21 A9,9 0 1 1 12,3 Z M9.1,9 A3,3 0 0 1 14.9,10 C14.9,12 12,13 12,13 M12,17 H12.01",
        ["alarm"] = "M12,21 A8,8 0 1 0 12,5 A8,8 0 1 0 12,21 Z M12,9 V13 L14.5,15 M5,3 L2,6 M22,6 L19,3 M6.4,19 L4.5,21.5 M17.6,19 L19.5,21.5",
        ["bell"] = "M6,8 A6,6 0 0 1 18,8 C18,15 21,17 21,17 H3 C3,17 6,15 6,8 Z M10.3,21 A1.94,1.94 0 0 0 13.7,21",
        ["power"] = "M12,2 V12 M18.4,6.6 A9,9 0 1 1 5.6,6.6",
        ["volume"] = "M11,5 L6,9 H2 V15 H6 L11,19 Z M15.5,8.5 A5,5 0 0 1 15.5,15.5 M19,5 A10,10 0 0 1 19,19",
        ["volume1"] = "M11,5 L6,9 H2 V15 H6 L11,19 Z M15.5,8.5 A5,5 0 0 1 15.5,15.5",
        ["mute"] = "M11,5 L6,9 H2 V15 H6 L11,19 Z M22,9 L16,15 M16,9 L22,15",
        ["clock"] = "M12,3 A9,9 0 1 1 12,21 A9,9 0 1 1 12,3 Z M12,7 V12 L15,14",
        ["restore"] = "M3,12 A9,9 0 1 0 6,5.3 L3,8 M3,3 V8 H8",
        ["panel"] = "M5,3 H19 A2,2 0 0 1 21,5 V19 A2,2 0 0 1 19,21 H5 A2,2 0 0 1 3,19 V5 A2,2 0 0 1 5,3 Z M15,3 V21",
        ["sidebar"] = "M5,3 H19 A2,2 0 0 1 21,5 V19 A2,2 0 0 1 19,21 H5 A2,2 0 0 1 3,19 V5 A2,2 0 0 1 5,3 Z M9,3 V21",
        ["layout"] = "M5,3 H19 A2,2 0 0 1 21,5 V19 A2,2 0 0 1 19,21 H5 A2,2 0 0 1 3,19 V5 A2,2 0 0 1 5,3 Z M3,9 H21 M9,21 V9",
        ["sticker"] = "M12,3 A9,9 0 1 1 3,12 A9,9 0 0 1 12,3 Z M8,14 C9,15.5 10.5,16 12,16 C13.5,16 15,15.5 16,14 M9,9 H9.01 M15,9 H15.01",
        ["tape"] = "M3,8 L5,7 L7,8 L9,7 L11,8 L13,7 L15,8 L17,7 L19,8 L21,7 V17 L19,16 L17,17 L15,16 L13,17 L11,16 L9,17 L7,16 L5,17 L3,16 Z",
        ["type"] = "M4,7 V4 H20 V7 M9,20 H15 M12,4 V20",
        ["speed"] = "M12,12 L16,8 M3.3,17 A9,9 0 1 1 20.7,17",
        ["moon"] = "M21,12.8 A9,9 0 1 1 11.2,3 A7,7 0 0 0 21,12.8 Z",
        ["sun"] = "M12,8 A4,4 0 1 1 12,16 A4,4 0 1 1 12,8 Z M12,2 V4 M12,20 V22 M4.9,4.9 L6.3,6.3 M17.7,17.7 L19.1,19.1 M2,12 H4 M20,12 H22 M4.9,19.1 L6.3,17.7 M17.7,6.3 L19.1,4.9",
        ["move"] = "M12,2 V22 M2,12 H22 M9,5 L12,2 L15,5 M9,19 L12,22 L15,19 M5,9 L2,12 L5,15 M19,9 L22,12 L19,15",
        ["rotate"] = "M21,12 A9,9 0 1 1 12,3 C14.52,3 16.93,4 18.74,5.74 L21,8 M21,3 V8 H16",
        ["grip"] = "M9,6 H9.01 M15,6 H15.01 M9,12 H9.01 M15,12 H15.01 M9,18 H9.01 M15,18 H15.01",
        ["pin"] = "M12,22 C12,22 19,15.8 19,10 A7,7 0 0 0 5,10 C5,15.8 12,22 12,22 Z M12,7.5 A2.5,2.5 0 1 1 12,12.5 A2.5,2.5 0 1 1 12,7.5 Z",
        ["coffee"] = "M17,8 H18 A4,4 0 0 1 18,16 H17 M3,8 H17 V17 A4,4 0 0 1 13,21 H7 A4,4 0 0 1 3,17 Z M6,2 V4 M10,2 V4 M14,2 V4",
        ["user"] = "M12,4 A4,4 0 1 1 12,12 A4,4 0 1 1 12,4 Z M4,21 A8,8 0 0 1 20,21",
        ["target"] = "M12,3 A9,9 0 1 1 12,21 A9,9 0 1 1 12,3 Z M12,7 A5,5 0 1 1 12,17 A5,5 0 1 1 12,7 Z M12,11 A1,1 0 1 1 12,13 A1,1 0 1 1 12,11 Z",
        ["camera"] = "M23,19 A2,2 0 0 1 21,21 H3 A2,2 0 0 1 1,19 V8 A2,2 0 0 1 3,6 H7 L9,3 H15 L17,6 H21 A2,2 0 0 1 23,8 Z M16,13 A4,4 0 1 1 8,13 A4,4 0 1 1 16,13 Z",
        ["paper"] = "M4,3 H20 V21 H4 Z M8,8 H16 M8,12 H16 M8,16 H13",
        ["hub"] = "M5,3 H9 A2,2 0 0 1 11,5 V9 A2,2 0 0 1 9,11 H5 A2,2 0 0 1 3,9 V5 A2,2 0 0 1 5,3 Z M15,3 H19 A2,2 0 0 1 21,5 V9 A2,2 0 0 1 19,11 H15 A2,2 0 0 1 13,9 V5 A2,2 0 0 1 15,3 Z M5,13 H9 A2,2 0 0 1 11,15 V19 A2,2 0 0 1 9,21 H5 A2,2 0 0 1 3,19 V15 A2,2 0 0 1 5,13 Z M17,13 A4,4 0 1 1 17,21 A4,4 0 1 1 17,13 Z",
        ["mail"] = "M4,5 H20 A2,2 0 0 1 22,7 V17 A2,2 0 0 1 20,19 H4 A2,2 0 0 1 2,17 V7 A2,2 0 0 1 4,5 Z M2.5,7 L12,13 L21.5,7",
        ["shapes"] = "M3,10 H13 A1,1 0 0 1 14,11 V20 A1,1 0 0 1 13,21 H4 A1,1 0 0 1 3,20 Z M10.2,10 A6,6 0 1 1 14,15.8",
        ["outline"] = "M6,4 H18 A2,2 0 0 1 20,6 V18 A2,2 0 0 1 18,20 H6 A2,2 0 0 1 4,18 V6 A2,2 0 0 1 6,4 Z",
        ["f:filled"] = "M6,4 H18 A2,2 0 0 1 20,6 V18 A2,2 0 0 1 18,20 H6 A2,2 0 0 1 4,18 V6 A2,2 0 0 1 6,4 Z",
        ["linewidth"] = "M4,6 H20 M4,12 H20 M4,18 H20",
        ["spiral"] = "M7,4 A2,2 0 1 0 7,8 M7,10 A2,2 0 1 0 7,14 M7,16 A2,2 0 1 0 7,20 M9,3 H20 V21 H9",
    };

    static readonly Dictionary<string, Geometry> cache = new();

    public static bool Has(string name) => D.ContainsKey(name) || D.ContainsKey("f:" + name);

    public static Geometry Geo(string name)
    {
        if (!cache.TryGetValue(name, out var g))
        {
            var key = D.ContainsKey(name) ? name : D.ContainsKey("f:" + name) ? "f:" + name : "note";
            g = Geometry.Parse(D[key]); g.Freeze(); cache[name] = g;
        }
        return g;
    }

    static bool Filled(string name) => !D.ContainsKey(name) && D.ContainsKey("f:" + name) || name.StartsWith("f:");

    /// <summary>Icon element; without a brush it binds to the nearest Control's Foreground.</summary>
    public static FrameworkElement Get(string name, double size = 18, double thick = 1.9, Brush brush = null, bool fill = false)
    {
        bool filled = fill || Filled(name);
        var p = new SPath
        {
            Data = Geo(name), StrokeThickness = filled ? 0.8 : thick,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            Width = 24, Height = 24, Stretch = Stretch.None, SnapsToDevicePixels = false
        };
        if (brush != null) { p.Stroke = brush; if (filled) p.Fill = brush; }
        else FollowText(p, filled);
        return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24, Children = { p } }, IsHitTestVisible = false };
    }

    /// <summary>The line (and fill) takes the text color of the control the shape sits in.</summary>
    public static void FollowText(Shape p, bool fill = false)
    {
#if MAC
        MacDraw.FollowText(p, fill);
#else
        Binding B() => new("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1), FallbackValue = Brushes.Gray };
        p.SetBinding(Shape.StrokeProperty, B());
        if (fill) p.SetBinding(Shape.FillProperty, B());
#endif
    }

    public static readonly string[] SectionIcons = { "book", "calendar", "cloud", "bulb", "check", "film", "music", "heart", "star", "chat", "home", "work", "plane", "cart", "game", "leaf", "coffee", "camera", "user", "target", "pin", "sparkle" };
}
