using System;
using System.Collections.Generic;
using UnityEngine;
using ProbablyStolenDoctor.Clinic;
using Object = UnityEngine.Object;

namespace ProbablyStolenDoctor.UI
{
    /// <summary>A miniature world photographed by its own orthographic camera. Coordinates are room pixels.</summary>
    internal sealed class PatientScene : IDisposable
    {
        private const int Layer = 30;
        // Room pixels, measured from its upper left. Include all four wheels and the instrument cart.
        private const int FrameX = 160, FrameY = 80, FrameHalfHeight = 80;
        internal const float UprightPatientLengthScale = .67f, NativePatientWidthScale = 1.13f;
        private readonly List<Object> assets = new List<Object>();
        private GameObject root, stage, patient;
        private Camera camera;
        private SpriteRenderer room, bedFurniture, body, manikin, manikinPlate, pads, shockPadA, shockPadB, probe, cuff, airway, gloves, lamp, monitorPower, monitorInput;
        private SpriteRenderer compressorBridge, compressorRam, stumpWrap;
        private Transform compressorArt;
        private bool fittedCompressorArtBound;
        private SpriteRenderer[] defibCable, upperLead, lowerLead;
        private Sprite fallbackRoom, legacyFurniture, uprightFurniture;
        private Sprite bagMask, circuitMask;
        private const int SilvaProfile = 12, SpareStampProfile = 13, ServiceStepsProfile = 14;
        private readonly Sprite[] bodies = new Sprite[15];
        private readonly Sprite[] uprightBodies = new Sprite[15];
        private readonly WardPatientRegions[] uprightRegions = new WardPatientRegions[15];
        private Texture2D uprightAtlas;
        private Color32[] regionPixels;
        private Color32[] uprightLowerPixels;
        private Color32[] tailoringPatterns;
        private bool tailoringChecked;
        private WardPatientRegions currentRegions;
        private WardPatientRegions manikinRegions;
        private WardNativePatient nativePatient;
        private LoadedMod mod;
        private int lastSeed = -1;
        private LimbLoss lastLimbLoss;
        private bool lastStumpDressed;
        private bool lastRenderedCompressorAttached;
        private bool lastRenderedMask;
        private bool lastRenderedCuffMeasuring;
        private BodyPart lastRenderedCuffSite;
        private string visitorSprite;
        private bool useFemaleFallback;
        private float nextRender, nextLookup;
        private double lastRenderedShock = -1, lastRenderedPadA = -1, lastRenderedPadB = -1;
        private Vector2? lastRenderedDefibSocket;
        private bool roomBound, patientBound, broken, disposed, occupied, lastUpright;
        public RenderTexture Image { get; private set; }
        internal Texture2D RoomBackdrop => room != null && room.sprite != null ? room.sprite.texture : null;
        internal Texture2D DefibElectrodeAtlas { get; private set; }
        internal bool UseUpright { get; set; }
        internal Texture2D WardInterior { get; set; }
        internal Texture2D RenderedInterior { get; private set; }
        internal float ViewportAspect { get; set; } = 2f;
        internal bool Upright => UseUpright && uprightFurniture != null && uprightAtlas != null;
        private Vector2 HeadAnchor => Upright ? new Vector2(156,51) : new Vector2(111,67);
        private float PoseAngle => Upright ? -90f : -21f;
        private Vector3 PoseScale => Upright ?
            new Vector3(UprightPatientLengthScale,nativePatient != null ? NativePatientWidthScale : .93f,1) :
            HasFittedBody ? new Vector3(1,WardNativePatient.FittedLegacyBreadth,1) : Vector3.one;

        public PatientScene()
        {
            try
            {
                Create();
            }
            catch (Exception error)
            {
                Fail(error);
            }
        }

        private void Create()
        {
            root = new GameObject("Doctor bedside diorama");
            Object.DontDestroyOnLoad(root);
            // A distant origin and a dedicated layer place this small stage outside gameplay cameras.
            root.transform.position = new Vector3(10000f, 10000f, 0f);
            stage = Child(root.transform, "Exam room and patient");
            var lens = Child(root.transform, "Bedside camera");
            lens.transform.localPosition = new Vector3(FrameX, -FrameY, -60);
            camera = lens.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = FrameHalfHeight;
            camera.aspect = 2;
            camera.nearClipPlane = .5f;
            camera.farClipPlane = 90;
            // The host adjusts orthographicSize on disabled cameras when it letterboxes its world.
            // This offscreen 320 × 160 stage shares one projection with its equipment and input.
            camera.projectionMatrix = Matrix4x4.Ortho(-FrameX,FrameX,-FrameHalfHeight,FrameHalfHeight,
                camera.nearClipPlane,camera.farClipPlane);
            camera.cullingMask = 1 << Layer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(33, 40, 42, 255);
            camera.allowHDR = false;
            camera.allowMSAA = false;
            var backup = new Paint(160, 80);
            backup.Box(0, 0, 160, 80, "353d42");
            backup.Box(0, 48, 160, 32, "252b31");
            for (int x = 0; x < 160; x += 27)
                backup.Box(x, 0, 1, 48, "414b4d");
            backup.Box(6, 10, 33, 24, "202a31");
            backup.Box(9, 13, 27, 18, "1a2730");
            backup.Box(13, 15, 11, 1, "658d8e");
            backup.Box(8, 40, 26, 20, "505b5c");
            backup.Box(10, 43, 21, 2, "929281");
            backup.Box(12, 62, 3, 6, "323839");
            fallbackRoom = SpriteOf(backup);
            room = Add(stage.transform, "Clinic room", fallbackRoom, FrameX, FrameY, 0);
            FitRoomLayer(room, backup.W, backup.H);
            AddBedAndEquipment();
            patient = Child(stage.transform, "Patient on trolley");
            Place(patient.transform, 111, 67);
            patient.transform.localRotation = Quaternion.Euler(0, 0, -21f);
            body = Add(patient.transform, "Complete reclining patient", null, 48, 0, 5);
            var wrap = new Paint(10, 8);
            wrap.Poly("534d41", 0,2, 2,0, 6,0, 9,2, 9,5, 7,7, 2,7, 0,5);
            wrap.Poly("b8bba3", 1,2, 3,1, 6,1, 8,3, 8,5, 6,6, 2,6, 1,5);
            wrap.Line(2, 2, 7, 3, "e1dec3");
            wrap.Line(2, 4, 7, 5, "818c7d");
            stumpWrap = Add(patient.transform, "Secured dressing on the stump", SpriteOf(wrap), 0, 0, 7);
            stumpWrap.enabled = false;
            var shell = new Paint(128, 40);
            shell.Poly("c3af8d",4,17,8,14,18,14,23,17,23,23,18,26,8,26,4,23);
            shell.Box(23,17,5,6,"56635e");
            shell.Poly("c3af8d",26,15,30,9,41,12,50,14,63,11,72,14,74,20,72,26,63,29,50,26,41,28,30,31,26,25);
            for (int side=0;side<2;side++)
            {
                int arm = side==0 ? 5 : 31, leg = side==0 ? 11 : 22;
                shell.Box(28,arm,20,5,"c3af8d"); shell.Box(46,arm,4,5,"56635e");
                shell.Box(50,arm,16,5,"b49e7e"); shell.Box(66,arm,11,5,"c3af8d");
                shell.Box(71,leg,18,7,"c3af8d"); shell.Box(89,leg,4,7,"56635e");
                shell.Box(93,leg,17,6,"b49e7e"); shell.Box(111,leg,10,7,"c3af8d");
            }
            shell.Box(66,33,3,2,"b16b58");
            manikin = Add(patient.transform, "Training shell and pulse bulb", SpriteOf(shell), 48, 0, 6);
            var plate = new Paint(12, 6);
            plate.Box(0,0,12,6,"56635e");
            plate.Box(1,1,10,4,"c3af8d");
            manikinPlate = Add(patient.transform, "Moving chest plate", SpriteOf(plate), 22.75f, 0, 7);
            manikin.enabled = manikinPlate.enabled = false;
            var ecg = new Paint(66, 31);
            ecg.Line(2, 15, 11, 11, "d2ccac");
            ecg.Line(11, 11, 24, 15, "aaa68e");
            ecg.Line(24, 15, 40, 23, "aaa68e");
            ecg.Line(40, 23, 65, 29, "aaa68e");
            ecg.Line(7, 20, 23, 20, "7c9b91");
            ecg.Line(23, 20, 42, 24, "7c9b91");
            ecg.Box(1, 14, 4, 3, "b8b9a3");
            ecg.Box(6, 18, 4, 3, "c4bf9d");
            pads = Add(patient.transform, "ECG leads", SpriteOf(ecg), 52, 0, 8);
            var electrode = new Paint(11, 9);
            electrode.Poly("434b47", 0,2, 2,0, 7,0, 9,2, 9,7, 7,9, 2,9, 0,7);
            electrode.Box(2, 2, 6, 5, "dcd8ba");
            electrode.Box(3, 3, 2, 3, "91704a");
            electrode.Box(8, 4, 3, 2, "343d3a");
            var shockElectrode = SpriteOf(electrode);
            shockPadA = Add(patient.transform, "Upper shock electrode", shockElectrode, 0, 0, 10);
            shockPadB = Add(patient.transform, "Lower shock electrode", shockElectrode, 0, 0, 10);
            shockPadA.enabled = shockPadB.enabled = false;
            var wire = new Paint(2, 3);
            wire.Box(0, 0, 2, 3, "2d3532");
            wire.Box(0, 1, 2, 1, "969788");
            var insulation = SpriteOf(wire);
            defibCable = CreateCable("Defibrillator lead", insulation, 5);
            upperLead = CreateCable("Upper electrode lead", insulation, 3);
            lowerLead = CreateCable("Lower electrode lead", insulation, 3);
            var cable = new Paint(53, 20);
            cable.Box(1, 1, 6, 4, "2c404a");
            cable.Box(2, 1, 3, 2, "91b8bb");
            cable.Line(6, 4, 20, 9, "547f83");
            cable.Line(20, 9, 52, 18, "547f83");
            probe = Add(patient.transform, "Finger probe", SpriteOf(cable), 69, 15, 8);
            var sleeve = new Paint(40, 22);
            sleeve.Line(11, 9, 16, 14, "465350");
            sleeve.Line(16, 14, 25, 18, "465350");
            sleeve.Line(25, 18, 32, 18, "465350");
            sleeve.Line(32, 18, 39, 15, "465350");
            sleeve.Line(13, 11, 17, 14, "8c9080");
            sleeve.Poly("313f45", 2, 3, 9, 2, 13, 5, 12, 11, 7, 13, 2, 10, 1, 7);
            sleeve.Poly("596b70", 3, 4, 9, 3, 12, 5, 10, 10, 6, 11, 3, 9);
            sleeve.Line(3, 5, 9, 4, "9baba0");
            sleeve.Line(4, 9, 8, 10, "819191");
            sleeve.Box(9, 6, 3, 3, "343f46");
            sleeve.Box(11, 8, 2, 2, "ae9970");
            cuff = Add(patient.transform, "Inflating pressure cuff and hose", SpriteOf(sleeve), 34, 7, 8);
            var mask = new Paint(37, 24);
            mask.Poly("598b89", 23, 7, 29, 6, 34, 9, 35, 13, 30, 16, 23, 13);
            mask.Poly("a6c5b5", 25, 8, 29, 7, 32, 10, 32, 12, 26, 13);
            mask.Line(28,8,28,11,"d7e4cd");
            mask.Box(27,6,4,3,"406165");
            mask.Box(28,6,2,2,"b6d3c6");
            circuitMask = SpriteOf(mask);
            mask.Line(23, 11, 14, 15, "a5bba8");
            mask.Line(14, 15, 8, 18, "6d998e");
            mask.Poly("739d8f", 0, 18, 6, 15, 11, 17, 10, 21, 3, 22);
            bagMask = SpriteOf(mask);
            airway = Add(patient.transform, "Assisted ventilation mask", bagMask, -14, -1, 8);
            var hands = new Paint(26, 26);
            hands.Poly("323d43", 0, 0, 8, 0, 14, 11, 14, 15, 11, 17, 7, 14);
            hands.Poly("657477", 2, 0, 7, 0, 12, 10, 8, 12);
            hands.Poly("93ada2", 8, 11, 12, 10, 18, 14, 17, 17, 13, 18, 7, 14);
            hands.Poly("4b5e5f", 13, 0, 19, 0, 22, 9, 22, 15, 19, 17, 15, 13);
            hands.Poly("a8c0ad", 17, 11, 21, 10, 24, 16, 22, 21, 17, 22, 13, 20, 14, 17);
            gloves = Add(patient.transform, "Compression gloves", SpriteOf(hands), 21, -13, 9);
            var bridge = new Paint(34, 30);
            bridge.Poly("344747", 0,25, 0,8, 5,1, 27,1, 33,7, 33,25, 27,25, 27,11, 6,11, 6,25);
            bridge.Poly("91a196", 2,23, 2,8, 7,3, 26,3, 31,8, 31,23, 28,23, 28,10, 6,10, 5,23);
            bridge.Box(12,4,11,7,"58675d");
            bridge.Box(19,6,2,2,"d1a15f");
            bridge.Box(0,24,7,3,"53605b"); bridge.Box(27,24,7,3,"53605b");
            compressorArt = Child(stage.transform,"Fitted compressor artwork").transform;
            compressorBridge = Add(compressorArt,"Chest compressor frame",SpriteOf(bridge),0,0,9);
            var ram = new Paint(10, 13);
            ram.Box(3,1,4,10,"a9ae99");
            ram.Box(1,9,8,3,"465754");
            compressorRam = Add(compressorArt,"Chest compressor piston",SpriteOf(ram,new Vector2(.5f,3f/13f)),0,0,8);
            compressorBridge.enabled = compressorRam.enabled = false;
            var status = new Paint(4, 2);
            status.Box(0, 0, 4, 2, "88bf96");
            lamp = Add(patient.transform, "Probe lamp", SpriteOf(status), 46, 8, 9);
            pads.enabled = probe.enabled = cuff.enabled = airway.enabled = gloves.enabled = lamp.enabled = false;
            stage.SetActive(false);
        }

        // The ward viewport is 1280x740 within a 1280x744 logical canvas. Match
        // its projected height so eyes and clothing details survive the camera pass.
        // Keep the established two-to-one projection and bound GPU memory on large displays.
        internal static int WardRenderHeight(int width,int height,int maximumTextureSize)
        {
            float canvasScale = Math.Min(width/1280f,height/744f);
            int desired = 32*(int)Math.Ceiling(740f*canvasScale/32f);
            int limit = Math.Min(1536,Math.Max(1,maximumTextureSize/2));
            return Math.Min(limit,Math.Max(320,desired));
        }

        private void FitCameraToViewport()
        {
            int height = WardRenderHeight(Screen.width,Screen.height,SystemInfo.maxTextureSize);
            if (Image != null && Image.height == height)
            {
                if (!Image.IsCreated()) Image.Create();
                return;
            }
            var target = new RenderTexture(height*2,height,16,RenderTextureFormat.ARGB32)
            {
                name = "Exam bay", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            if (!target.Create())
            {
                Object.Destroy(target);
                return;
            }
            RenderTexture previous = Image;
            camera.targetTexture = target;
            Image = target;
            if (previous != null)
            {
                previous.Release();
                Object.Destroy(previous);
            }
        }

        private void AddBedAndEquipment()
        {
            var furniture = new Paint(320, 160);
            // Floor shadow, wheeled undercarriage, stretcher legs and diagonal tie rods.
            furniture.Poly("33383b", 65, 111, 100, 92, 250, 126, 219, 151, 192, 151);
            furniture.Poly("444b4c", 80, 103, 108, 85, 233, 116, 206, 139);
            furniture.Poly("666f6d", 84, 100, 106, 88, 227, 117, 205, 134);
            furniture.Line(86, 102, 205, 136, "999c8b");
            foreach (var leg in new[] { new Vector2(81, 79), new Vector2(112, 61),
                                        new Vector2(205, 119), new Vector2(233, 103) })
            {
                int x = (int)leg.x, y = (int)leg.y;
                furniture.Box(x, y, 5, 27, "323e44");
                furniture.Box(x + 1, y, 2, 23, "798681");
                furniture.Box(x - 2, y + 22, 8, 5, "485458");
                furniture.Poly("252c31", x-3, y+27, x, y+24, x+3, y+25, x+4, y+29, x+1, y+32, x-3, y+31);
                furniture.Box(x, y+27, 2, 2, "828a80");
            }
            // Rails support a foam mattress and slightly raised head section.
            furniture.Poly("30393d", 69, 73, 105, 49, 244, 98, 244, 106, 208, 132, 69, 82);
            furniture.Poly("596968", 70, 75, 208, 123, 243, 100, 243, 105, 208, 129, 70, 81);
            furniture.Line(71, 80, 207, 128, "9a9d89");
            furniture.Poly("777e72", 69, 71, 105, 47, 244, 96, 244, 102, 208, 125, 69, 77);
            furniture.Poly("a9ac92", 70, 70, 105, 46, 244, 96, 208, 120);
            furniture.Poly("989f8a", 75, 70, 106, 49, 235, 96, 207, 115);
            furniture.Poly("b9baa1", 78, 68, 104, 49, 149, 64, 119, 86);
            furniture.Line(118, 84, 145, 65, "858e7f");
            furniture.Line(133, 91, 162, 71, "a9af98");
            furniture.Line(165, 101, 191, 84, "b3b49b");
            furniture.Line(179, 108, 205, 91, "8b9481");
            furniture.Line(71, 70, 207, 119, "d0ceb0");
            furniture.Line(208, 119, 241, 97, "c0c2a5");
            furniture.Poly("898f81", 82, 68, 103, 51, 130, 60, 132, 64, 109, 80, 84, 73);
            furniture.Poly("d3cbae", 82, 66, 104, 51, 130, 60, 109, 76, 84, 71);
            furniture.Line(84, 66, 104, 53, "e0d8b8");
            furniture.Line(108, 74, 126, 61, "bab69d");
            // Fallback cart and dock. The dock stays dark until a sensor is attached.
            furniture.Box(252, 77, 3, 46, "404b50"); furniture.Box(272, 77, 3, 46, "4f5a5b");
            furniture.Box(250, 117, 7, 5, "33393f"); furniture.Box(271, 118, 7, 5, "33393f");
            furniture.Box(245, 78, 36, 5, "485456"); furniture.Box(245, 77, 36, 2, "acac95");
            furniture.Box(248, 101, 31, 3, "727e77"); furniture.Box(253, 95, 11, 6, "a39473");
            furniture.Box(247, 53, 32, 24, "343d40"); furniture.Box(248, 53, 30, 22, "9a9f8c");
            furniture.Box(251, 56, 21, 14, "39484a"); furniture.Box(252, 57, 19, 12, "24383a");
            furniture.Box(273, 57, 3, 3, "c4b596"); furniture.Box(274, 63, 2, 6, "5b6967");
            furniture.Box(251, 71, 11, 1, "727f73"); furniture.Box(268, 72, 6, 1, "68766e");
            bedFurniture = Add(stage.transform, "Stretcher, pillow and monitor cart", SpriteOf(furniture), 160, 80, 1);
            legacyFurniture = bedFurniture.sprite;
            var display = new Paint(17, 10);
            display.Box(0, 0, 17, 10, "334e49");
            display.Line(1, 2, 6, 2, "8fae94");
            display.Line(2, 7, 14, 7, "587b6c");
            for (int x = 3; x < 16; x += 4) display.Box(x, 4, 1, 1, "6f8c7c");
            monitorPower = Add(stage.transform, "Monitor display backlight", SpriteOf(display), 261, 63, 2);
            var lead = new Paint(65, 59);
            lead.Line(0, 42, 13, 47, "405352"); lead.Line(13, 47, 26, 50, "405352");
            lead.Line(26, 50, 38, 49, "445751"); lead.Line(38, 49, 49, 36, "52635c");
            lead.Line(49, 36, 54, 13, "607264"); lead.Line(54, 13, 59, 0, "738170");
            monitorInput = Add(stage.transform, "Monitor patient cable", SpriteOf(lead), 224, 105, 2);
            monitorPower.enabled = monitorInput.enabled = false;
        }

        public void Update(ClinicView view, int seed, bool patientPresent, double padAProgress = 0, double padBProgress = 0,
            BodyPart cuffSite = BodyPart.None, LimbLoss limbLoss = LimbLoss.None, bool stumpDressed = false,
            Vector2? defibSocket = null, bool ventilatorRunning = false)
        {
            if (broken || disposed || view == null)
                return;
            bool changed = lastSeed != seed || occupied != patientPresent || lastLimbLoss != limbLoss || lastUpright != Upright;
            bool alive = view.Stage != ClinicStage.Failed && view.Stage != ClinicStage.HandedOver && view.Stage != ClinicStage.DiedPeacefully;
            bool showMask = alive && (view.AirwaySupported || ventilatorRunning);
            occupied = patientPresent;
            if (!changed && (Upright ? WardInterior : null) == RenderedInterior && stumpDressed == lastStumpDressed && view.LastShockTime == lastRenderedShock &&
                padAProgress == lastRenderedPadA && padBProgress == lastRenderedPadB &&
                view.CompressorAttached == lastRenderedCompressorAttached &&
                showMask == lastRenderedMask &&
                view.CuffMeasuring == lastRenderedCuffMeasuring && cuffSite == lastRenderedCuffSite &&
                defibSocket == lastRenderedDefibSocket && Time.unscaledTime < nextRender)
                return;
            nextRender = Time.unscaledTime + .1f;
            lastRenderedShock = view.LastShockTime;
            lastRenderedPadA = padAProgress;
            lastRenderedPadB = padBProgress;
            lastRenderedDefibSocket = defibSocket;
            lastStumpDressed = stumpDressed;
            try
            {
                FitCameraToViewport();
                if (Image == null || !Image.IsCreated()) return;
                if (changed)
                {
                    lastSeed = seed;
                    lastLimbLoss = limbLoss;
                    patientBound = false;
                    nextLookup = 0;
                    bool trainingShell = visitorSprite == "doctor_manikin_bed";
                    manikin.enabled = manikinPlate.enabled = trainingShell;
                    body.enabled = !trainingShell;
                }

                if ((!roomBound || !patientBound) && Time.unscaledTime >= nextLookup)
                {
                    nextLookup = Time.unscaledTime + 2f;
                    BindArt(seed,limbLoss);
                }
                // The full-screen ward draws its scenery to the physical window. Its patient and
                // furniture stay on the original projection shared with the bedside hit targets.
                room.enabled = !UseUpright;
                camera.backgroundColor = UseUpright ? Color.clear : (Color)new Color32(33,40,42,255);
                lastUpright = Upright;
                bedFurniture.sprite = Upright ? uprightFurniture : legacyFurniture;
                // Each upgraded interior already contains the matching trolley and cast shadows.
                bedFurniture.enabled = !Upright || WardInterior == null;

                float time = (float)view.Time;
                float rise = alive ? 1.6f*(float)view.ChestRise : 0;
                float compression = alive ? (float)view.CompressionDepth : 0;
                double shockAge = view.Time - view.LastShockTime;
                float lift = view.LastShockTime < 0 || shockAge < 0 || shockAge >= .28 ? 0f :
                    (float)(1 - shockAge / .28);
                if (Upright) lift = 0;
                Vector2 anchor = HeadAnchor;
                Place(patient.transform,anchor.x,anchor.y - 3f * lift);
                patient.transform.localRotation = Quaternion.Euler(0,0,PoseAngle + 2.5f * lift);
                patient.transform.localScale = PoseScale;
                float chestMotion = compression - rise;
                float bodyMotion = Upright ? 0 : chestMotion * .35f;
                Place(body.transform, 48, bodyMotion);
                body.transform.localScale = HasFittedBody ? new Vector3(1,WardNativePatient.FittedBodyBreadth,1) : Vector3.one;
                bool shell = manikin.enabled;
                bool armLoss = limbLoss == LimbLoss.RightForearm;
                stumpWrap.enabled = !shell && stumpDressed && limbLoss != LimbLoss.None;
                if (stumpWrap.enabled)
                {
                    float stumpY = Upright ? (armLoss ? 12 : -5.4f) : (armLoss ? 10 : 7);
                    var stump = new Vector2(armLoss ? 34 : Upright ? 77 : 76,stumpY);
                    if (HasFittedBody)
                        stump = nativePatient.Stump;
                    Place(stumpWrap.transform,stump.x,stump.y + bodyMotion);
                }
                if (shell)
                {
                    // Only the sprung sternum insert recedes into its socket.
                    float press = Mathf.Clamp01(compression);
                    Place(manikinPlate.transform,22.75f + .85f*press - .35f*rise,0);
                    manikinPlate.transform.localScale = new Vector3(1-.19f*press,1-.13f*press,1);
                    manikinPlate.color = Color.Lerp(Color.white,new Color(.73f,.75f,.71f),press);
                }
                Vector2 chest = RestChest();
                float surfaceMotion = shell ? 0 : chestMotion;
                float chestX = chest.x, chestY = chest.y + surfaceMotion;
                bool leftProbe = view.OximeterSite == BodyPart.LeftHand;
                Vector2 uprightFinger = UprightBodyAnchor(leftProbe ? BodyPart.LeftHand : BodyPart.RightHand,limbLoss);
                float fingerX = shell || Upright ? uprightFinger.x-16 : armLoss && leftProbe ? 47 : 53;
                float fingerY = (shell || Upright ? uprightFinger.y-20 : armLoss && leftProbe ? -7 : 8) + (shell ? 0 : bodyMotion);
                if (HasFittedBody)
                {
                    var finger = FittedSite(leftProbe ? BodyPart.LeftHand : BodyPart.RightHand);
                    fingerX = finger.x; fingerY = finger.y + bodyMotion;
                }
                Place(pads.transform, chestX + 28, chestY - 2);
                Place(probe.transform, fingerX + 23.5f, fingerY + 8);
                Place(lamp.transform, fingerX, fingerY - 1);
                Vector2 face = HasFittedBody ? FittedSite(BodyPart.Head) : Vector2.zero;
                Place(airway.transform,shell ? -8f : face.x-4.5f,shell ? 2 : face.y);
                if (shell)
                    Place(gloves.transform,manikinPlate.transform.localPosition.x - 4,-7 + .5f*compression);
                else
                    Place(gloves.transform,chestX - 3,chestY - 7 + 3*compression);
                bool compressorVisible = alive && patientPresent && view.CompressorAttached;
                if (compressorVisible) PlaceCompressor(chest,view.PoweredCprActive ? compression : 0f);
                float padA = Mathf.Clamp01((float)padAProgress), padB = Mathf.Clamp01((float)padBProgress);
                shockPadA.enabled = alive && patientPresent && padA > 0;
                shockPadB.enabled = alive && patientPresent && padB > 0;
                Vector2 upperPad = RestPad(1), lowerPad = RestPad(2);
                // The upright patient sprite is stationary even while the CPR piston is moving.
                float padMotion = Upright ? 0 : surfaceMotion;
                Place(shockPadA.transform, upperPad.x - 14 * (1 - padA), upperPad.y + padMotion - 19 * (1 - padA));
                Place(shockPadB.transform, lowerPad.x + 16 * (1 - padB), lowerPad.y + padMotion - 25 * (1 - padB));
                UpdateDefibCables(defibSocket);
                cuff.enabled = alive && cuffSite != BodyPart.None && (!armLoss || cuffSite == BodyPart.LeftUpperArm);
                if (cuff.enabled)
                {
                    float swell = view.CuffMeasuring ? 1f + .10f * (1f + Mathf.Sin(time * 4.5f)) : 1f;
                    cuff.transform.localScale = new Vector3(1, swell, 1);
                    bool leftCuff = cuffSite == BodyPart.LeftUpperArm;
                    float armY = Upright ? (leftCuff ? -12 : 12) : (leftCuff ? -6 : 3);
                    var arm = HasFittedBody ? FittedSite(cuffSite) : shell ?
                        UprightBodyAnchor(cuffSite,LimbLoss.None) - new Vector2(16,20) : new Vector2(21,armY);
                    Place(cuff.transform, arm.x + 13, arm.y + (shell ? 0 : chestMotion) + 4 * swell);
                }
                pads.enabled = view.EcgConnected;
                probe.enabled = view.OximeterConnected && (!armLoss || leftProbe);
                monitorPower.enabled = !Upright && (view.EcgConnected || view.OximeterConnected || view.CuffMeasuring);
                monitorInput.enabled = monitorPower.enabled;
                airway.sprite = ventilatorRunning && Upright && WardInterior != null ? circuitMask : bagMask;
                airway.enabled = showMask;
                gloves.enabled = alive && view.CprActive && !view.PoweredCprActive;
                compressorBridge.enabled = compressorRam.enabled = compressorVisible;
                lamp.enabled = alive && probe.enabled && view.PulseRate.Validity == MeasurementValidity.Reliable && time * view.PulseRate.Value / 60.0 % 1.0 < .22;
                patient.SetActive(patientPresent);
                stage.SetActive(true);
                try
                {
                    camera.Render();
                    RenderedInterior = Upright ? WardInterior : null;
                    lastRenderedCompressorAttached = view.CompressorAttached;
                    lastRenderedMask = showMask;
                    lastRenderedCuffMeasuring = view.CuffMeasuring;
                    lastRenderedCuffSite = cuffSite;
                }
                finally
                {
                    stage.SetActive(false);
                }
            }
            catch (Exception error)
            {
                Fail(error);
            }
        }

        private SpriteRenderer[] CreateCable(string name,Sprite insulation,int segments)
        {
            // Above the patient and below the actual pads, including their connector lugs.
            var cable = new SpriteRenderer[segments];
            for (int i = 0; i < cable.Length; i++)
            {
                cable[i] = Add(stage.transform,name,insulation,0,0,9);
                cable[i].enabled = false;
            }
            return cable;
        }

        private void UpdateDefibCables(Vector2? outlet)
        {
            if (!outlet.HasValue || !shockPadA.enabled && !shockPadB.enabled)
            {
                DrawCable(defibCable);
                DrawCable(upperLead);
                DrawCable(lowerLead);
                return;
            }

            Vector2 socket = outlet.Value;
            if (Upright)
            {
                var uprightJunction = new Vector2(177,75);
                DrawCable(defibCable,socket,new Vector2(socket.x-4,socket.y+1.6f),new Vector2(219,93),
                    new Vector2(205,89),new Vector2(190,84),uprightJunction);
                if (shockPadA.enabled)
                    DrawCable(upperLead,uprightJunction,new Vector2(172,68),ElectrodePin(shockPadA));
                else DrawCable(upperLead);
                if (shockPadB.enabled)
                    DrawCable(lowerLead,uprightJunction,new Vector2(167,78),ElectrodePin(shockPadB));
                else DrawCable(lowerLead);
                return;
            }
            // Leave the equipment shelf and cross the bed rail before splitting to the two electrodes.
            Vector2 junction = new Vector2(171,76);
            DrawCable(defibCable,socket,new Vector2(socket.x-4,socket.y+1.6f),new Vector2(217,92),
                new Vector2(202,86),new Vector2(187,81),junction);
            if (shockPadA.enabled)
                DrawCable(upperLead,junction,new Vector2(164,74),new Vector2(153,75),ElectrodePin(shockPadA));
            else DrawCable(upperLead);
            if (shockPadB.enabled)
                DrawCable(lowerLead,junction,new Vector2(167,85),new Vector2(159,89),ElectrodePin(shockPadB));
            else DrawCable(lowerLead);
        }

        private Vector2 ElectrodePin(SpriteRenderer pad)
        {
            Vector3 pin = stage.transform.InverseTransformPoint(pad.transform.TransformPoint(new Vector3(5.25f,0,0)));
            return new Vector2(pin.x,-pin.y);
        }

        private static void DrawCable(SpriteRenderer[] cable,params Vector2[] points)
        {
            for (int segment = 0; segment < cable.Length; segment++)
            {
                SpriteRenderer sleeve = cable[segment];
                sleeve.enabled = points.Length > segment + 1;
                if (!sleeve.enabled) continue;
                Vector2 start = points[segment], end = points[segment + 1], direction = end - start;
                Transform piece = sleeve.transform;
                Place(piece,(start.x+end.x)*.5f,(start.y+end.y)*.5f);
                piece.localScale = new Vector3((direction.magnitude+1)*.5f,.6f,1);
                piece.localRotation = Quaternion.Euler(0,0,-Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg);
            }
        }

        private void PlaceCompressor(Vector2 chest,float compression)
        {
            // The patient supplies the anchor. The mounted hardware has its own square-pixel basis.
            Transform pose = patient.transform;
            compressorArt.localPosition = pose.localPosition +
                pose.localRotation * Vector3.Scale(new Vector3(chest.x,-chest.y,0),pose.localScale);
            float roomVerticalScale = ViewportAspect/camera.aspect;
            compressorArt.localScale = new Vector3(1,roomVerticalScale,1);

            Vector3 across = pose.localRotation*Vector3.right;
            float angle = Upright ? 0 : Mathf.Atan2(across.y/roomVerticalScale,across.x)*Mathf.Rad2Deg;
            Quaternion rotation = Quaternion.Euler(0,0,angle);
            Vector3 travel = rotation*Vector3.down;
            compressorBridge.transform.localRotation = compressorRam.transform.localRotation = rotation;
            compressorBridge.transform.localPosition = -5f*travel;
            compressorRam.transform.localPosition = -(fittedCompressorArtBound ? 1.25f : 2.8f)*(1f-compression)*travel;
        }

        public void SetVisitorSprite(string key, bool femaleFallback = false)
        {
            if (visitorSprite == key && useFemaleFallback == femaleFallback) return;
            visitorSprite = key;
            useFemaleFallback = femaleFallback;
            lastSeed = -1;
        }

        private void BindArt(int seed, LimbLoss limbLoss)
        {
            if (!roomBound)
            {
                if (mod == null)
                    foreach (var loaded in ModLoader.Mods)
                        if (loaded.Manifest != null && loaded.Manifest.ID == "probably_stolen_doctor")
                        {
                            mod = loaded;
                            break;
                        }

                Texture2D roomTexture;
                if (mod != null && mod.Textures != null && mod.Textures.TryGetValue("doctor_bedside_room", out roomTexture) && roomTexture != null)
                {
                    room.sprite = SpriteFrom(roomTexture, new Rect(0, 0, roomTexture.width, roomTexture.height));
                    FitRoomLayer(room, roomTexture.width, roomTexture.height);
                    if (mod.Textures.TryGetValue("doctor_bedside_furniture", out var furnitureTexture) &&
                        furnitureTexture != null && furnitureTexture.width == roomTexture.width &&
                        furnitureTexture.height == roomTexture.height)
                    {
                        legacyFurniture = SpriteFrom(furnitureTexture,
                            new Rect(0, 0, furnitureTexture.width, furnitureTexture.height));
                        FitRoomLayer(bedFurniture, furnitureTexture.width, furnitureTexture.height);
                        if (mod.Textures.TryGetValue("doctor_bedside_ward_trolley",out var uprightTexture) &&
                            uprightTexture != null && uprightTexture.width == furnitureTexture.width &&
                            uprightTexture.height == furnitureTexture.height)
                            uprightFurniture = SpriteFrom(uprightTexture,new Rect(0,0,uprightTexture.width,uprightTexture.height));
                        UnityEngine.Debug.Log("[Doctor Training] Bedside scene bound layered furniture art.");
                    }
                    if (mod.Textures.TryGetValue("doctor_patient_bodies_upright",out var patientTexture) &&
                        patientTexture != null && patientTexture.width == 512 && patientTexture.height == 160)
                        uprightAtlas = patientTexture;
                    if (mod.Textures.TryGetValue("doctor_patient_lower_bodies_upright",out var lowerTexture) &&
                        lowerTexture != null && lowerTexture.width == 1024 && lowerTexture.height == 320 && lowerTexture.isReadable)
                        uprightLowerPixels = lowerTexture.GetPixels32();
                    if (mod.Textures.TryGetValue("doctor_patient_regions_upright",out var regionTexture) &&
                        regionTexture != null && regionTexture.width == 512 && regionTexture.height == 160 && regionTexture.isReadable)
                        regionPixels = regionTexture.GetPixels32();
                    roomBound = true;
                    UnityEngine.Debug.Log("[Doctor Training] Bedside scene rendered with clinic room art.");
                }
            }

            if (!fittedCompressorArtBound && mod?.Textures != null &&
                mod.Textures.TryGetValue("doctor_cp_installed",out var compressor) &&
                compressor != null && compressor.width == 104 && compressor.height == 48)
            {
                compressorBridge.sprite = SpriteFrom(compressor,new Rect(0,4,80,44),pixelsPerUnit:2);
                compressorRam.sprite = SpriteFrom(compressor,new Rect(82,16,22,32),pixelsPerUnit:2,
                    pivot:new Vector2(.5f,9f/32f));
                fittedCompressorArtBound = true;
            }

            if (DefibElectrodeAtlas == null && mod?.Textures != null &&
                mod.Textures.TryGetValue("doctor_defib_electrodes",out var electrodes) &&
                electrodes != null && electrodes.width == 88 && electrodes.height == 34)
            {
                DefibElectrodeAtlas = electrodes;
                shockPadA.sprite = SpriteFrom(electrodes,new Rect(0,0,44,34),pixelsPerUnit:4);
                shockPadB.sprite = SpriteFrom(electrodes,new Rect(44,0,44,34),pixelsPerUnit:4);
            }

            if (patientBound || mod?.Textures == null) return;
            nativePatient?.Dispose();
            nativePatient = null;
            currentRegions = null;
            if (visitorSprite == "doctor_manikin_bed")
            {
                if (mod.Textures.TryGetValue("doctor_manikin_bed", out var shell) && shell != null &&
                    shell.width == 256 && shell.height == 80)
                {
                    if (manikin.sprite.texture != shell) manikin.sprite = SpriteFrom(shell,new Rect(0,0,shell.width,shell.height),2);
                    if (mod.Textures.TryGetValue("doctor_manikin_plate", out var plate) && plate != null &&
                        manikinPlate.sprite.texture != plate)
                        manikinPlate.sprite = SpriteFrom(plate,new Rect(0,0,plate.width,plate.height),2);
                    if (manikinRegions == null && mod.Textures.TryGetValue("doctor_manikin_sites", out var sites) &&
                        sites != null && sites.width == 80 && sites.height == 256 && sites.isReadable)
                    {
                        var pixels = sites.GetPixels32();
                        var owners = new byte[pixels.Length];
                        for (int y=0;y<sites.height;y++)
                            for (int x=0;x<sites.width;x++)
                                owners[y*sites.width+x] = pixels[(sites.height-1-y)*sites.width+x].r;
                        manikinRegions = new WardPatientRegions(owners,2);
                    }
                    currentRegions = manikinRegions;
                }
                patientBound = true;
                return;
            }

            Texture2D atlas = uprightAtlas;
            if (!Upright && (!mod.Textures.TryGetValue("doctor_patient_bodies",out atlas) || atlas == null)) return;
            int index = limbLoss switch
            {
                LimbLoss.RightForearm => SpareStampProfile,
                LimbLoss.LeftLowerLeg => ServiceStepsProfile,
                _ when useFemaleFallback => 5, // Original low-bun model in both body atlases.
                _ => visitorSprite == "doctor_silva_bed" ? SilvaProfile : BodyProfile(visitorSprite,seed,SilvaProfile)
            };
            nativePatient = WardNativePatient.RefinedVisitor(visitorSprite,seed,useFemaleFallback,limbLoss,out var poseKey);
            if (nativePatient != null)
                UnityEngine.Debug.Log("[Doctor Training] Fitted bedside portrait: "+poseKey+" (refined pose)");
            else if (!String.IsNullOrEmpty(visitorSprite))
            {
                string key = visitorSprite == "doctor_silva_bed" ? "doctor_silva" : visitorSprite;
                var dictionary = SpriteDict.Instance?.spriteDictionary;
                Sprite portrait = null;
                dictionary?.TryGetValue(key,out portrait);
                if (portrait == null && key == "doctor_silva") mod.Sprites?.TryGetValue(key,out portrait);
                if (key == "doctor_silva") nativePatient = WardNativePatient.ComposeSilva(portrait,limbLoss);
                string bodySource = nativePatient != null ? "Silva" : "native tailoring";
                if (nativePatient == null && portrait != null)
                {
                    if (!tailoringChecked)
                    {
                        tailoringPatterns = WardNativePatient.LoadTailoring();
                        tailoringChecked = true;
                    }
                    nativePatient = WardNativePatient.ComposeTailored(key,portrait,tailoringPatterns,limbLoss);
                }
                if (nativePatient != null && nativePatient.Fitted)
                    UnityEngine.Debug.Log("[Doctor Training] Fitted bedside portrait: "+key+" ("+bodySource+")");
                if (nativePatient == null && Upright && portrait != null)
                    nativePatient = WardNativePatient.Compose(portrait,uprightLowerPixels,regionPixels,index,limbLoss);
            }
            if (nativePatient != null)
            {
                body.sprite = nativePatient.Sprite;
                currentRegions = nativePatient.Regions;
                patientBound = true;
                return;
            }
            Sprite[] poses = Upright ? uprightBodies : bodies;
            if (poses[index] == null)
            {
                const int frameWidth = 128, frameHeight = 40, columns = 4;
                int x = index % columns * frameWidth, y = atlas.height - (1 + index / columns) * frameHeight;
                poses[index] = SpriteFrom(atlas,new Rect(x,y,frameWidth,frameHeight));
            }
            body.sprite = poses[index];
            currentRegions = Upright && regionPixels != null ?
                (uprightRegions[index] ??= new WardPatientRegions(regionPixels,index)) : null;
            patientBound = true;
        }

        internal bool TryGetWardContour(Rect rect,Rect crop,out WardPatientRegions regions,out Rect bounds)
        {
            regions = currentRegions;
            bounds = default;
            if (!Upright || !occupied || !patientBound || regions == null ||
                !TryProjectRestPose(-16,20,rect,crop,out var start) ||
                !TryProjectRestPose(112,-20,rect,crop,out var end)) return false;
            bounds = new Rect(start.x,start.y,end.x-start.x,end.y-start.y);
            return true;
        }

        // Points are authored against the same reclining atlas as tools/draw-patients.py.
        // Use the resting pose for hit targets. Rendered motion stays inside those targets.
        internal bool TryProjectBodyPart(BodyPart part,Rect rect,Rect crop,LimbLoss loss,out Vector2 point)
        {
            point = default;
            if (!occupied || !patientBound || patient == null || camera == null) return false;
            Vector2 atlas = Upright || HasFittedBody || manikin.enabled ? UprightBodyAnchor(part,loss) : part switch
            {
                BodyPart.Head => new Vector2(16,19),
                BodyPart.Chest => new Vector2(38,17),
                BodyPart.Abdomen => new Vector2(55,18),
                BodyPart.RightUpperArm => new Vector2(40,29),
                BodyPart.RightForearm => new Vector2(loss == LimbLoss.RightForearm ? 50 : 52,31),
                BodyPart.RightHand => new Vector2(65,29),
                BodyPart.LeftUpperArm => new Vector2(32,15),
                BodyPart.LeftForearm => new Vector2(49,13),
                BodyPart.LeftHand => new Vector2(61,13),
                BodyPart.RightThigh => new Vector2(76,21),
                BodyPart.RightLowerLeg => new Vector2(99,20),
                BodyPart.RightFoot => new Vector2(115,18),
                BodyPart.LeftThigh => new Vector2(77,28),
                BodyPart.LeftLowerLeg => new Vector2(loss == LimbLoss.LeftLowerLeg ? 93 : 102,28),
                BodyPart.LeftFoot => new Vector2(120,26),
                _ => Vector2.zero
            };
            if (atlas == Vector2.zero) return false;
            if (nativePatient != null && !nativePatient.TryAnchor(part,atlas,out atlas)) return false;
            return TryProjectRestPose(atlas.x-16,atlas.y-20,rect,crop,out point);
        }

        private static Vector2 UprightBodyAnchor(BodyPart part,LimbLoss loss) => part switch
        {
            BodyPart.Head => new Vector2(16,20),
            BodyPart.Chest => new Vector2(38,20),
            BodyPart.Abdomen => new Vector2(63,20),
            BodyPart.RightUpperArm => new Vector2(37,32),
            BodyPart.RightForearm => loss == LimbLoss.RightForearm ? new Vector2(50,32) : new Vector2(57,33.3f),
            BodyPart.RightHand => new Vector2(73,34.3f),
            BodyPart.LeftUpperArm => new Vector2(37,8),
            BodyPart.LeftForearm => new Vector2(57,6.7f),
            BodyPart.LeftHand => new Vector2(73,5.7f),
            BodyPart.RightThigh => new Vector2(81,25.4f),
            BodyPart.RightLowerLeg => new Vector2(99,25.4f),
            BodyPart.RightFoot => new Vector2(116,25.4f),
            BodyPart.LeftThigh => new Vector2(81,14.6f),
            BodyPart.LeftLowerLeg => new Vector2(loss == LimbLoss.LeftLowerLeg ? 93 : 99,14.6f),
            BodyPart.LeftFoot => new Vector2(116,14.6f),
            _ => Vector2.zero
        };

        internal bool TryProjectDefibPad(int pad,Rect rect,Rect crop,out Vector2 point)
        {
            point = default;
            if (!occupied || patient == null || camera == null) return false;
            Vector2 target = RestPad(pad);
            return TryProjectRestPose(target.x,target.y,rect,crop,out point);
        }

        private bool HasFittedBody => nativePatient != null && nativePatient.Fitted;

        private Vector2 FittedSite(BodyPart part)
        {
            Vector2 atlas = UprightBodyAnchor(part,lastLimbLoss);
            if (nativePatient.TryAnchor(part,atlas,out Vector2 center)) atlas = center;
            return atlas - new Vector2(16,20);
        }

        private Vector2 RestChest() => HasFittedBody ? FittedSite(BodyPart.Chest) :
            manikin.enabled ? new Vector2(22,0) : new Vector2(23,Upright ? 0 : -3);

        private Vector2 RestPad(int pad)
        {
            if (!manikin.enabled && currentRegions != null && currentRegions.TryChestPad(pad,out var atlas))
                return atlas - new Vector2(16,20);
            if (manikin.enabled || Upright) return pad == 1 ? new Vector2(16.5f,5.75f) : new Vector2(29f,-4.5f);
            return RestChest() + (pad == 1 ? new Vector2(1,-1) : new Vector2(17,6));
        }

        private bool TryProjectRestPose(float x,float y,Rect rect,Rect crop,out Vector2 point)
        {
            Vector2 anchor = HeadAnchor;
            Vector3 offset = Quaternion.Euler(0,0,PoseAngle)*Vector3.Scale(new Vector3(x,-y,0),PoseScale);
            Vector3 world = stage.transform.TransformPoint(new Vector3(anchor.x,-anchor.y,0)+offset);
            Vector3 uv = camera.WorldToViewportPoint(world);
            point = new Vector2(rect.x+(uv.x-crop.x)/crop.width*rect.width,
                rect.y+(1-(uv.y-crop.y)/crop.height)*rect.height);
            return rect.Contains(point);
        }

        private Sprite SpriteFrom(Texture2D texture,Rect frame,float pixelsPerUnit = 1,Vector2? pivot = null)
        {
            texture.filterMode = FilterMode.Point;
            return Own(Sprite.Create(texture,frame,pivot ?? new Vector2(.5f,.5f),pixelsPerUnit,0,SpriteMeshType.FullRect));
        }

        private static int BodyProfile(string key,int seed,int profiles)
        {
            uint hash;
            unchecked
            {
                hash = string.IsNullOrEmpty(key) ? (uint)seed * 2654435761u : 2166136261u;
                if (!string.IsNullOrEmpty(key))
                    foreach (char character in key) hash = (hash ^ character) * 16777619u;
            }
            return (int)(hash % (uint)profiles);
        }

        private static void FitRoomLayer(SpriteRenderer layer, int width, int height)
        {
            // Artwork density can change without moving the bed or patient in stage coordinates.
            layer.transform.localScale = new Vector3(FrameX * 2f / width, FrameY * 2f / height, 1);
        }

        private static GameObject Child(Transform parent, string name)
        {
            var obj = new GameObject(name);
            obj.layer = Layer;
            obj.transform.SetParent(parent, false);
            return obj;
        }

        private static void Place(Transform transform, float x, float y)
        {
            transform.localPosition = new Vector3(x, -y, 0);
        }

        private SpriteRenderer Add(Transform parent, string name, Sprite sprite, float x, float y, int order)
        {
            var obj = Child(parent, name);
            Place(obj.transform, x, y);
            var renderer = obj.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = order;
            return renderer;
        }

        private T Own<T>(T asset)
            where T : Object
        {
            assets.Add(asset);
            return asset;
        }

        private Sprite SpriteOf(Paint p,Vector2? pivot = null)
        {
            var texture = Own(new Texture2D(p.W, p.H, TextureFormat.RGBA32, false));
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.SetPixels32(p.Pixels);
            texture.Apply(false, true);
            return Own(Sprite.Create(texture, new Rect(0, 0, p.W, p.H), pivot ?? new Vector2(.5f,.5f),1,0,SpriteMeshType.FullRect));
        }

        private void Fail(Exception error)
        {
            broken = true;
            UnityEngine.Debug.LogWarning("[Doctor Training] Bedside camera unavailable: " + error.Message);
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            nativePatient?.Dispose();
            nativePatient = null;
            manikinRegions?.Dispose();
            foreach (var regions in uprightRegions) regions?.Dispose();
            if (camera != null)
                camera.targetTexture = null;
            if (Image != null)
            {
                Image.Release();
                Object.Destroy(Image);
                Image = null;
            }

            if (root != null)
                Object.Destroy(root);
            for (int i = assets.Count - 1; i >= 0; i--)
                if (assets[i] != null)
                    Object.Destroy(assets[i]);
            assets.Clear();
        }

        // Small original pixel-art pieces, drawn once when the clinic opens.
        private sealed class Paint
        {
            public readonly int W, H;
            public readonly Color32[] Pixels;
            public Paint(int width, int height)
            {
                W = width;
                H = height;
                Pixels = new Color32[W * H];
            }

            private static Color32 Ink(string hex)
            {
                int n = Convert.ToInt32(hex, 16);
                return new Color32((byte)(n >> 16), (byte)(n >> 8), (byte)n, 255);
            }

            private void Dot(int x, int y, Color32 c)
            {
                if (x >= 0 && y >= 0 && x < W && y < H)
                    Pixels[(H - 1 - y) * W + x] = c;
            }

            public void Box(int x, int y, int w, int h, string hex)
            {
                var c = Ink(hex);
                for (int j = y; j < y + h; j++)
                    for (int i = x; i < x + w; i++)
                        Dot(i, j, c);
            }

            public void Line(int ax, int ay, int bx, int by, string hex)
            {
                var c = Ink(hex);
                int n = Math.Max(Math.Abs(bx - ax), Math.Abs(by - ay));
                for (int i = 0; i <= n; i++)
                {
                    float t = n == 0 ? 0 : (float)i / n;
                    Dot(Mathf.RoundToInt(Mathf.Lerp(ax, bx, t)), Mathf.RoundToInt(Mathf.Lerp(ay, by, t)), c);
                }
            }

            public void Poly(string hex, params int[] points)
            {
                var c = Ink(hex);
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        bool inside = false;
                        for (int i = 0, j = points.Length - 2; i < points.Length; j = i, i += 2)
                        {
                            int xi = points[i], yi = points[i + 1], xj = points[j], yj = points[j + 1];
                            if ((yi > y) != (yj > y) && x < (float)(xj - xi) * (y - yi) / (yj - yi) + xi)
                                inside = !inside;
                        }

                        if (inside)
                            Dot(x, y, c);
                    }
            }
        }
    }
}
