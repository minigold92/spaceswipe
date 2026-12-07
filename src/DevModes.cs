using System.Drawing.Imaging;

namespace SpaceSwipe;

/// <summary>
/// 개발용 실행 모드.
///  --simulate &lt;동작&gt; &lt;결과파일&gt; [스크린샷.png]  : 합성 터치 프레임을 실제 파이프라인에 흘려 전환까지 실행
///  --touch-log &lt;파일&gt; [초]                      : 실제 터치패드 프레임을 기록 (HID 해석 확인용)
/// </summary>
internal static class DevModes
{
    public static int Simulate(string[] args)
    {
        string kind = args[0], resultFile = args[1];
        string? shotFile = args.Length > 2 ? args[2] : null;
        // 세 번째 인자가 폴더면: 시작부터 전환 뒤 0.5초까지 화면을 연속 캡처해 프레임별로 저장
        bool sequence = shotFile != null && (shotFile.EndsWith('\\') || Directory.Exists(shotFile));
        var captured = new List<(long Ms, Bitmap Image)>();
        bool stopCapture = false;
        Thread? capThread = null;
        if (sequence) {
            Directory.CreateDirectory(shotFile!);
            capThread = new Thread(() => {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (!Volatile.Read(ref stopCapture))
                    captured.Add((sw.ElapsedMilliseconds, Grab(4)));
            }) { IsBackground = true };
            capThread.Start();
        }
        Log.Enabled = true;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var settings = new Settings();
        using var controller = new SwipeController(settings);
        int before = VirtualDesktops.Current;
        var started = DateTime.Now;
        string vertical = "";
        // 위/아래 동작마다 0.7초 뒤 포커스 창 클래스를 남긴다 (작업 보기/바탕 화면이 실제로 열리고 닫혔는지)
        controller.Recognizer.Vertical += v => {
            var probe = new System.Windows.Forms.Timer { Interval = 700, Enabled = true };
            probe.Tick += (_, _) => {
                probe.Dispose();
                vertical += $"{v}>{Native.ClassName(Native.GetForegroundWindow())};";
            };
        };

        void Finish(int from, int to)
        {
            File.WriteAllText(resultFile, $"kind={kind} before={before} from={from} to={to} after={VirtualDesktops.Current} vertical={vertical} ms={(DateTime.Now - started).TotalMilliseconds:F0}");
            if (!sequence) {
                Application.ExitThread();
                return;
            }
            new System.Windows.Forms.Timer { Interval = 500, Enabled = true }.Tick += (_, _) => {
                Volatile.Write(ref stopCapture, true);
                capThread!.Join();
                for (int n = 0; n < captured.Count; n++)
                    captured[n].Image.Save(Path.Combine(shotFile!, $"{n:000}-{captured[n].Ms:0000}ms.png"), ImageFormat.Png);
                Application.ExitThread();
            };
        }
        controller.Finished += Finish;

        var frames = Script(kind, out int shotAt);
        var feeder = new System.Windows.Forms.Timer { Interval = 1 };
        int i = 0;
        double t0 = Environment.TickCount64;
        feeder.Tick += (_, _) => {
            // 프레임마다 정해 둔 시각이 지나면 넣는다 (타이머 해상도와 무관하게 시간 기준)
            double now = Environment.TickCount64 - t0;
            while (i < frames.Count && frames[i].TimeMs <= now) {
                controller.Recognizer.OnFrame(frames[i]);
                if (i == shotAt && shotFile != null && !sequence)
                    Capture(shotFile);
                if (i == shotAt && kind == "external")
                    VirtualDesktops.GoTo(before + 1);   // 밀던 도중 다른 쪽(Windows 제스처 흉내)이 데스크톱을 바꿈
                i++;
            }
            if (i >= frames.Count) {
                feeder.Stop();
                if (kind is "up" or "down" or "two-finger" || kind.StartsWith("v:"))
                    new System.Windows.Forms.Timer { Interval = 1000, Enabled = true }.Tick += (_, _) => Finish(before, VirtualDesktops.Current);
            }
        };
        feeder.Start();
        new System.Windows.Forms.Timer { Interval = 8000, Enabled = true }.Tick += (_, _) => {
            File.WriteAllText(resultFile, $"kind={kind} TIMEOUT");
            Application.ExitThread();
        };
        Application.Run();
        return 0;
    }

    /// <summary>합성 동작: 세 손가락을 놓고, 정해진 만큼 움직이고(일정 시간 동안), 뗀다.</summary>
    private static List<TouchFrame> Script(string kind, out int shotAt)
    {
        if (kind.StartsWith("v:")) {
            shotAt = -1;
            return VerticalScript(kind[2..]);
        }
        // (가로 이동량, 세로 이동량, 이동 시간 ms, 이동 중 멈춤 ms, 손가락 수)
        var (dx, dy, moveMs, holdMs, fingers) = kind switch {
            "left" or "external" or "stall" => (-0.35, 0.0, 260, 150, 3),   // 손가락을 왼쪽으로: 오른쪽 데스크톱
            "right" => (0.35, 0.0, 260, 150, 3),
            "cancel-left" => (-0.10, 0.0, 300, 200, 3),  // 조금만 천천히: 제자리로
            "flick-left" => (-0.08, 0.0, 50, 0, 3),      // 짧고 빠르게: 넘어감
            "edge-right" => (0.35, 0.0, 260, 150, 3),    // 왼쪽 끝에서 오른쪽으로: 더 갈 곳 없음
            "up" => (0.0, -0.12, 150, 0, 3),
            "down" => (0.0, 0.12, 150, 0, 3),
            "two-finger" => (-0.35, 0.0, 260, 0, 2),
            _ => throw new ArgumentException("unknown simulation: " + kind),
        };
        var list = new List<TouchFrame>();
        double t = 50;
        Contact[] At(double ox, double oy, bool tip) =>
            Enumerable.Range(0, fingers).Select(k => new Contact(k + 1, 0.4 + 0.1 * k + ox, 0.5 + oy, tip)).ToArray();
        list.Add(new TouchFrame(At(0, 0, true), t));
        int steps = Math.Max(1, moveMs / 8);
        int half = steps / 2;
        shotAt = -1;
        for (int s = 1; s <= steps; s++) {
            t += 8;
            double p = s / (double)steps;
            list.Add(new TouchFrame(At(dx * p, dy * p, true), t));
            if (s == half && holdMs > 0) {
                for (int h = 0; h < holdMs / 8; h++) {    // 중간에 잠깐 멈춤 (이때 스크린샷)
                    t += 8;
                    list.Add(new TouchFrame(At(dx * p, dy * p, true), t));
                    if (h == holdMs / 16)
                        shotAt = list.Count - 1;
                }
            }
        }
        t += 8;
        list.Add(new TouchFrame(At(dx, dy, false), t));
        t += 8;
        list.Add(new TouchFrame(Array.Empty<Contact>(), t));
        if (kind == "stall")
            list.RemoveRange(list.Count - 2, 2);          // 손을 뗀 보고가 오지 않음: 감시가 1초 뒤 끝내야 함
        return list;
    }

    /// <summary>
    /// 위/아래 경로: "-0.12,0.2/-0.12" = 한 터치에서 위로 0.12 갔다가 아래로 내려 +0.2 지점까지, 떼고 1.2초 뒤 다시 위로 0.12.
    /// 숫자는 터치 시작점 기준 세로 위치(위 -, 아래 +).
    /// </summary>
    private static List<TouchFrame> VerticalScript(string path)
    {
        var list = new List<TouchFrame>();
        double t = 50;
        static Contact[] At(double oy, bool tip) =>
            Enumerable.Range(0, 3).Select(k => new Contact(k + 1, 0.4 + 0.1 * k, 0.5 + oy, tip)).ToArray();
        foreach (string touch in path.Split('/')) {
            double y = 0;
            list.Add(new TouchFrame(At(0, true), t));
            foreach (string p in touch.Split(',')) {
                double target = double.Parse(p, System.Globalization.CultureInfo.InvariantCulture);
                int steps = (int)Math.Max(4, Math.Abs(target - y) / 0.006);
                for (int s = 1; s <= steps; s++) {
                    t += 8;
                    list.Add(new TouchFrame(At(y + (target - y) * s / steps, true), t));
                }
                y = target;
            }
            t += 8;
            list.Add(new TouchFrame(At(y, false), t));
            t += 8;
            list.Add(new TouchFrame(Array.Empty<Contact>(), t));
            t += 1200;
        }
        return list;
    }

    private static void Capture(string file)
    {
        using var img = Grab(3);
        img.Save(file, ImageFormat.Png);
    }

    /// <summary>주 모니터 화면을 1/scale 크기로 캡처.</summary>
    private static Bitmap Grab(int scale)
    {
        var b = Screen.PrimaryScreen!.Bounds;
        using var bmp = new Bitmap(b.Width, b.Height);
        using (var g = Graphics.FromImage(bmp))
            g.CopyFromScreen(b.Location, Point.Empty, b.Size);
        return new Bitmap(bmp, b.Width / scale, b.Height / scale);
    }

    public static int TouchLog(string[] args)
    {
        string file = args[0];
        int seconds = args.Length > 1 ? int.Parse(args[1]) : 20;
        using var writer = new StreamWriter(file);
        using var pad = new Touchpad();
        int frames = 0;
        pad.Frame += f => {
            frames++;
            writer.WriteLine($"{f.TimeMs:F0}ms tips={f.TipCount} "
                + string.Join(" ", f.Contacts.Select(c => $"#{c.Id}{(c.Tip ? "" : "(up)")}({c.X:F3},{c.Y:F3})")));
        };
        new System.Windows.Forms.Timer { Interval = seconds * 1000, Enabled = true }.Tick += (_, _) => Application.ExitThread();
        Application.Run();
        writer.WriteLine($"frames={frames} device: {pad.DeviceSummary}");
        return 0;
    }

    /// <summary>--record &lt;폴더&gt; [초]: 화면을 연속 캡처 (실제 손가락 제스처를 프레임 단위로 보기 위함). 파일 이름은 시각.</summary>
    public static int Record(string[] args)
    {
        string dir = args[0];
        int seconds = args.Length > 1 ? int.Parse(args[1]) : 15;
        Directory.CreateDirectory(dir);
        var jpeg = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);
        var quality = new EncoderParameters(1) { Param = { [0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 75L) } };
        var frames = new List<(DateTime At, byte[] Data)>();
        var end = DateTime.Now.AddSeconds(seconds);
        while (DateTime.Now < end) {
            var at = DateTime.Now;
            using var img = Grab(5);
            using var ms = new MemoryStream();
            img.Save(ms, jpeg, quality);
            frames.Add((at, ms.ToArray()));
        }
        foreach (var (at, data) in frames)
            File.WriteAllBytes(Path.Combine(dir, $"{at:HH-mm-ss.fff}.jpg"), data);
        return 0;
    }
}
