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
        // chain: 두 칸을 넘기려면 오른쪽에 데스크톱 두 개가 필요하다. 모자라면 만들고 끝나면 지운다
        var created = new List<int>();
        if (kind == "chain")
            while (VirtualDesktops.Count <= before + 2)
                created.Add(VirtualDesktops.Create());
        string events = "";
        // 위/아래, 오므리기/벌리기마다 0.7초 뒤 포커스 창을 남긴다 (작업 보기/바탕 화면/시작 메뉴가 실제로 열리고 닫혔는지)
        void Probe(string what)
        {
            var probe = new System.Windows.Forms.Timer { Interval = 700, Enabled = true };
            probe.Tick += (_, _) => {
                probe.Dispose();
                events += $"{what}>{Native.ClassName(Native.GetForegroundWindow())}/{Native.ForegroundProcessName()};";
            };
        }
        controller.Recognizer.Vertical += v => Probe(v.ToString());
        controller.Recognizer.Pinch += g => Probe("Pinch" + g);

        void Finish(int from, int to)
        {
            File.WriteAllText(resultFile, $"kind={kind} before={before} from={from} to={to} after={VirtualDesktops.Current} events={events} ms={(DateTime.Now - started).TotalMilliseconds:F0}");
            if (created.Count > 0) {           // 시뮬레이션용으로 만든 데스크톱 정리
                VirtualDesktops.GoTo(before);
                Thread.Sleep(150);
                foreach (int n in created.OrderByDescending(n => n))
                    VirtualDesktops.Remove(n, before);
            }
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
                if (kind is "up" or "down" or "two-finger" || kind.StartsWith("v:") || kind.Contains("pinch") || kind.Contains("spread"))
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
        shotAt = -1;
        if (kind.StartsWith("v:"))
            return VerticalScript(kind[2..]);
        switch (kind) {
            // 넘어가는 중(앞 밀기의 애니메이션이 도는 0.06초 뒤)에 다시 잡기
            case "catch-back": return Touches((Slide(-0.25), 100, 60), (Slide(0.3), 150, 0));   // 반대로 밀어 제자리로
            case "tap-catch": return Touches((Slide(-0.25), 100, 60), (Slide(0), 120, 0));      // 잡기만: 가까운 페이지로
            case "chain": return Touches((Slide(-0.25), 100, 60), (Slide(-0.25), 100, 0));      // 이어 밀어 두 칸
            // 엄지와 세 손가락
            case "pinch-in": return Touches((Hand(1, 0.45), 200, 0));
            case "spread": return Touches((Hand(0.6, 1), 200, 0));
            case "pinch-spread": return Touches((Hand(1, 0.45), 200, 1200), (Hand(0.6, 1), 200, 0));
            case "spread-pinch": return Touches((Hand(0.6, 1), 200, 1200), (Hand(1, 0.45), 200, 0));
            case "wait": return new List<TouchFrame>();   // 손가락 없이 대기 (창을 화면 끝으로 끄는 테스트)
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

    /// <summary>터치 여러 번: (모양, 움직이는 시간 ms, 뗀 뒤 다음 터치까지 ms). 모양(p, 닿음)은 p=0→1로 움직이는 손가락들.</summary>
    private static List<TouchFrame> Touches(params (Func<double, bool, Contact[]> Shape, int MoveMs, int GapMs)[] touches)
    {
        var list = new List<TouchFrame>();
        double t = 50;
        foreach (var (shape, moveMs, gapMs) in touches) {
            list.Add(new TouchFrame(shape(0, true), t));
            int steps = Math.Max(1, moveMs / 8);
            for (int s = 1; s <= steps; s++) {
                t += 8;
                list.Add(new TouchFrame(shape(s / (double)steps, true), t));
            }
            t += 8;
            list.Add(new TouchFrame(shape(1, false), t));
            t += 8;
            list.Add(new TouchFrame(Array.Empty<Contact>(), t));
            t += gapMs;
        }
        return list;
    }

    /// <summary>세 손가락을 가로로 dx만큼 민다.</summary>
    private static Func<double, bool, Contact[]> Slide(double dx) => (p, tip) =>
        Enumerable.Range(0, 3).Select(k => new Contact(k + 1, 0.4 + 0.1 * k + dx * p, 0.5, tip)).ToArray();

    /// <summary>엄지와 세 손가락: 손 크기를 from에서 to 배로 (1보다 작아지면 오므리기).</summary>
    private static Func<double, bool, Contact[]> Hand(double from, double to) => (p, tip) => {
        double s = from + (to - from) * p;
        (double X, double Y)[] shape = { (-0.18, 0.2), (-0.1, -0.12), (0, -0.16), (0.1, -0.12) };   // 엄지, 검지, 중지, 약지
        return shape.Select((o, k) => new Contact(11 + k, 0.5 + o.X * s, 0.55 + o.Y * s, tip)).ToArray();
    };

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
