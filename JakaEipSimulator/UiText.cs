namespace JakaEipSimulator;

/// <summary>
/// 界面和日志的中文 / 日文。按钮上的「中文」「日本語」不翻译，两种语言下都看得到。
/// 已经写进日志框的旧行不改写，切换之后新出现的文字用当前语言。
/// </summary>
internal static class UiText
{
    public static bool IsJapanese { get; private set; }

    public static event Action? LanguageChanged;

    public static void Use(bool japanese)
    {
        if (IsJapanese == japanese)
            return;
        IsJapanese = japanese;
        LanguageChanged?.Invoke();
    }

    private static string Pick(string zh, string ja) => IsJapanese ? ja : zh;

    public static string WindowTitle => Pick(
        "JAKA 总线模拟器 - 株式会社ナレッジクロス",
        "JAKA バスシミュレータ - 株式会社ナレッジクロス");

    public static string RobotIpLabel => Pick("控制柜 IP", "制御盤 IP");

    public static string RpiLabel => Pick("周期 ms", "周期 ms");

    public static string LocalIpLabel => Pick("本机 IP", "自機 IP");

    public static string Connect => Pick("连接", "接続");

    public static string Disconnect => Pick("断开", "切断");

    public static string JoinMulticast => Pick("加入组播（与参照工具一致）", "マルチキャストに参加（参照ツールと同じ）");

    public static string LogTitle => Pick("日志", "ログ");

    public static string ClearAll => Pick("全部关闭", "すべてオフ");

    public static string DiTitle => Pick("DI 1–64  写给控制柜", "DI 1–64  制御盤へ書込み");

    public static string DoTitle => Pick("DO 1–64  从控制柜读取", "DO 1–64  制御盤から読取り");

    public static string DigitalTab => Pick("数字 DI/DO", "デジタル DI/DO");

    public static string AnalogTab => Pick("模拟 AI/AO", "アナログ AI/AO");

    public static string EdsLabel => Pick("EDS", "EDS");

    public static string ChooseEds => Pick("选择", "選択");

    public static string AiTitle => Pick("AI 1–48  写给控制柜", "AI 1–48  制御盤へ書込み");

    public static string AoTitle => Pick("AO 1–48  从控制柜读取", "AO 1–48  制御盤から読取り");

    public static string IntGroup => Pick("1–24  整数", "1–24  整数");

    public static string FloatGroup => Pick("25–48  浮点，小数点后 6 位", "25–48  浮動小数、小数点以下 6 桁");

    public static string ClearAnalog => Pick("全部清零", "すべて 0");

    public static string AiTip(int number, AnalogKind kind) => kind switch
    {
        AnalogKind.Float => Pick($"AI{number}：浮点，写给控制柜，小数点后 6 位", $"AI{number}：浮動小数。制御盤へ書く。小数点以下 6 桁"),
        AnalogKind.UInt16 => Pick($"AI{number}：无符号整数 0–65535，写给控制柜", $"AI{number}：符号なし整数 0–65535。制御盤へ書く"),
        AnalogKind.Int16 => Pick($"AI{number}：有符号整数 -32768–32767，写给控制柜", $"AI{number}：符号付き整数 -32768–32767。制御盤へ書く"),
        _ => Pick($"AI{number}：整数，写给控制柜", $"AI{number}：整数。制御盤へ書く")
    };

    public static string AoTip(int number, AnalogKind kind) => kind switch
    {
        AnalogKind.Float => Pick($"AO{number}：浮点，从控制柜读取，只读", $"AO{number}：浮動小数。制御盤から読む。読取り専用"),
        AnalogKind.UInt16 => Pick($"AO{number}：无符号整数，从控制柜读取，只读", $"AO{number}：符号なし整数。制御盤から読む。読取り専用"),
        AnalogKind.Int16 => Pick($"AO{number}：有符号整数，从控制柜读取，只读", $"AO{number}：符号付き整数。制御盤から読む。読取り専用"),
        _ => Pick($"AO{number}：整数，从控制柜读取，只读", $"AO{number}：整数。制御盤から読む。読取り専用")
    };

    public static string MissingChannel(string name) => Pick(
        $"{name}：这份 EDS 里没有这一路",
        $"{name}：この EDS に該当チャンネルがありません");

    public static string AiWarningTitle => Pick(
        "写入 AI - 株式会社ナレッジクロス",
        "AI 書込み - 株式会社ナレッジクロス");

    public static string AiWarningBody(int number, string value, bool connected) => Pick(
        connected
            ? $"即将把 AI{number:00} 写成 {value}。这个数会按周期发给控制柜，机器人可能因此动作。\n\n是否继续？"
            : $"即将把 AI{number:00} 写成 {value}。连接后这个数会按周期发给控制柜，机器人可能因此动作。\n\n是否继续？",
        connected
            ? $"AI{number:00} を {value} にします。この値は周期的に制御盤へ送られ、ロボットが動作する可能性があります。\n\n続行しますか？"
            : $"AI{number:00} を {value} にします。接続後、この値は周期的に制御盤へ送られ、ロボットが動作する可能性があります。\n\n続行しますか？");

    public static string EdsLoaded(string name, int outputBytes, int inputBytes) => Pick(
        $"已载入 EDS {name}。写给控制柜 {outputBytes} 字节，从控制柜读取 {inputBytes} 字节。",
        $"EDS {name} を読み込みました。制御盤へ {outputBytes} バイト、制御盤から {inputBytes} バイト。");

    public static string EdsMissing(string list) => Pick(
        "这份 EDS 里没有：" + list,
        "この EDS にないチャンネル：" + list);

    public static string EdsComplete => Pick(
        "DI、DO、AI、AO 的位置都在这份 EDS 里。",
        "DI、DO、AI、AO の位置はすべてこの EDS にあります。");

    public static string EdsFailed(string message) => Pick(
        "EDS 没有读成：" + message,
        "EDS を読めませんでした：" + message);

    public static string EdsWhileConnected => Pick(
        "请先断开，再更换 EDS。",
        "EDS を換える前に切断してください。");

    public static string AnalogRejected(int number, AnalogKind kind) => kind switch
    {
        AnalogKind.UInt16 => Pick(
            $"AI{number:00} 超出 0–65535，已恢复原值。",
            $"AI{number:00} は 0–65535 の範囲外です。元の値に戻しました。"),
        AnalogKind.Int16 => Pick(
            $"AI{number:00} 超出 -32768–32767，已恢复原值。",
            $"AI{number:00} は -32768–32767 の範囲外です。元の値に戻しました。"),
        AnalogKind.Float => Pick(
            $"AI{number:00} 不是有效浮点，已恢复原值。",
            $"AI{number:00} は有効な浮動小数ではありません。元の値に戻しました。"),
        _ => Pick(
            $"AI{number:00} 不是有效数字，已恢复原值。整数用十进制，浮点用小数点。",
            $"AI{number:00} は有効な数値ではありません。元の値に戻しました。整数は十進、浮動小数は小数点です。")
    };

    public static string ProtocolEip => "EtherNet/IP";

    public static string ProtocolModbus => "Modbus";

    public static string ProtocolLabel => Pick("协议", "プロトコル");

    public static string RoleLabel => Pick("角色", "役割");

    public static string RoleMaster => Pick("主站", "マスタ");

    public static string RoleSlave => Pick("从站", "スレーブ");

    public static string PortLabel => Pick("端口", "ポート");

    public static string UnitLabel => Pick("从站号", "スレーブ番号");

    public static string PollLabel => Pick("轮询 ms", "ポーリング ms");

    public static string ListenIpLabel => Pick("监听 IP", "待受 IP");

    public static string DiAddressLabel => Pick("DI 起始", "DI 開始");

    public static string DoAddressLabel => Pick("DO 起始", "DO 開始");

    public static string AiAddressLabel => Pick("AI 起始", "AI 開始");

    public static string AoAddressLabel => Pick("AO 起始", "AO 開始");

    public static string MbDiTitle => Pick("DI 1–128  写给控制柜", "DI 1–128  制御盤へ書込み");

    public static string MbDoTitle => Pick("DO 1–128  从控制柜读取", "DO 1–128  制御盤から読取り");

    public static string MbAiTitle => Pick("AI 1–64  写给控制柜", "AI 1–64  制御盤へ書込み");

    public static string MbAoTitle => Pick("AO 1–64  从控制柜读取", "AO 1–64  制御盤から読取り");

    public static string MbUintGroup => Pick("1–16  无符号整数", "1–16  符号なし整数");

    public static string MbSignedGroup => Pick("17–32  有符号整数", "17–32  符号付き整数");

    public static string MbFloatGroup => Pick("33–64  浮点，小数点后 6 位", "33–64  浮動小数、小数点以下 6 桁");

    public static string MbMasterMap => Pick(
        "按手册附录四：DI 线圈从 40 写 128 路（功能码 15），DO 离散输入从 8 读 128 路（功能码 02），AI 保持寄存器从 100（功能码 16），AO 输入寄存器从 96（功能码 04）。浮点占两个寄存器，高字在前。",
        "マニュアル付録四：DI はコイル 40 から 128 点（機能コード 15）、DO はディスクリート入力 8 から 128 点（機能コード 02）、AI は保持レジスタ 100 から（機能コード 16）、AO は入力レジスタ 96 から（機能コード 04）。浮動小数はレジスタ 2 個、上位ワードが先。");

    public static string MbSlaveHint => Pick(
        "从站时，控制柜扩展 I/O 的起始地址要和这里一致。DI 用功能码 01 或 02 读，DO 用 05 或 15 写线圈。一个扩展模块最多 64 路数字、32 路模拟，后半段要再加一个模块。",
        "スレーブ時は、制御盤の拡張 I/O の開始アドレスをここに合わせます。DI は機能コード 01 または 02 で読取り、DO は 05 または 15 でコイルへ書込みます。拡張モジュール 1 台はデジタル 64 点、アナログ 32 点までです。");

    public static string StartupProtocol => Pick(
        "未连接时可以切换 EtherNet/IP 和 Modbus。同一时间只连一种。",
        "未接続のとき EtherNet/IP と Modbus を切り替えられます。同時に接続するのは 1 種類だけです。");

    public static string ModbusConnecting(string local, string target, int port, int unit) => Pick(
        $"正在从 {local} 连接 {target}:{port}，从站号 {unit}。本程序是主站。",
        $"{local} から {target}:{port} へ接続しています。スレーブ番号 {unit}。このプログラムがマスタです。");

    public static string ModbusListening(string local, int port, int unit) => Pick(
        $"已在 {local}:{port} 监听，从站号 {unit}。等待控制柜来连。",
        $"{local}:{port} で待受中。スレーブ番号 {unit}。制御盤からの接続を待っています。");

    public static string ModbusReady => Pick(
        "Modbus 已接通。DI 和 AI 按轮询写出，DO 和 AO 按轮询读入。",
        "Modbus が接続されました。DI と AI はポーリングで書込み、DO と AO はポーリングで読取ります。");

    public static string ModbusClientIn(string remote) => Pick(
        $"主站 {remote} 已连入。",
        $"マスタ {remote} が接続しました。");

    public static string ModbusRejected(byte code) => Pick(
        $"控制柜返回 Modbus 异常 {code}。地址或数量与附录四不一致时会出现。",
        $"制御盤が Modbus 例外 {code} を返しました。アドレスまたは数量が付録四と違うときに出ます。");

    public static string ModbusPortRefused(int port) => Pick(
        $"控制柜拒绝了 {port}。请确认 Zu App 里 Modbus TCP 已打开，端口与这里一致。",
        $"制御盤が {port} を拒否しました。Zu App で Modbus TCP が有効か、ポートが一致するかを確認してください。");

    public static string ModbusBadPort => Pick("端口要在 1–65535。Modbus TCP 常用 502。", "ポートは 1–65535。Modbus TCP は通常 502。");

    public static string ModbusBadUnit => Pick("从站号要在 1–247。", "スレーブ番号は 1–247。");

    public static string ModbusAddressOverlap => Pick(
        "起始地址重叠了。DI 和 DO 不能落在同一段，AI 和 AO 也不能。",
        "開始アドレスが重なっています。DI と DO、AI と AO は同じ範囲にできません。");

    public static string ModbusBadAddress => Pick(
        "起始地址要在 0–65535，并且加上通道数量后不能超过 65535。",
        "開始アドレスは 0–65535。チャンネル数を足しても 65535 を超えないようにしてください。");

    public static string ModbusPortInUse(int port) => Pick(
        $"本机端口 {port} 已被占用。",
        $"自機のポート {port} は使用中です。");

    public static string ChannelOn => Pick(" 路接通", " 点オン");

    public static string LanguageSwitched => Pick("界面已切换为中文。", "表示言語を日本語に切り替えました。");

    public static string PointToPoint => Pick("点对点", "ポイントツーポイント");

    public static string Multicast => Pick("组播", "マルチキャスト");

    public static string DiTip(int number) => Pick(
        $"DI{number}：本程序写给控制柜的数字输入",
        $"DI{number}：このプログラムが制御盤へ書くデジタル入力");

    public static string DoTip(int number) => Pick(
        $"DO{number}：从控制柜读到的数字输出，只读",
        $"DO{number}：制御盤から読むデジタル出力。読取り専用");

    public static string Status(string key, string arg) => key switch
    {
        "bad-ip" => Pick("IP 无效", "IP が無効"),
        "no-local" => Pick("未选本机 IP", "自機 IP 未選択"),
        "connecting" => Pick("正在连接…", "接続中…"),
        "waiting" => Pick("已连接，等待 IO", "接続済み、IO 待ち"),
        "failed" => Pick("连接失败", "接続失敗"),
        "io-lost" => Pick($"IO 中断 {arg} s", $"IO 途絶 {arg} 秒"),
        "io-live" => Pick("IO 运行中", "IO 運転中"),
        _ => Pick("未连接", "未接続")
    };

    public static string StartupRole => Pick(
        "本程序是 EtherNet/IP 主站，相当于 PLC。控制柜是从站，不会来连本程序。",
        "このプログラムは EtherNet/IP のマスタ（PLC 相当）です。制御盤はスレーブで、こちらへ接続しに来ることはありません。");

    public static string StartupSameAsReference => Pick(
        "连接方式和参照工具相同：先绑定本机网卡的 UDP 2222，再发不带地址项的 ForwardOpen。",
        "参照ツールと同じ手順です。先に自機 NIC の UDP 2222 をバインドし、ソケットアドレス項目のない ForwardOpen を送ります。");

    public static string StartupExclusive => Pick(
        "参照工具如果还显示「I/O 正常」，先在那边断开。独占连接同时只能有一个主站。",
        "参照ツールが「I/O 正常」のままなら、先にそちらを切断してください。排他接続のマスタは同時に 1 台だけです。");

    public static string InvalidIpLog => Pick(
        "请输入 IPv4 地址，例如 10.10.10.10。",
        "IPv4 アドレスを入力してください。例: 10.10.10.10。");

    public static string NeedLocalIpLog => Pick(
        "请选择和机器人同一网段的本机网卡，例如 192.168.3.204。",
        "ロボットと同じネットワークの自機 NIC を選んでください。例: 192.168.3.204。");

    public static string ConnectingLog(string localIp, string targetIp, int rpi) => Pick(
        $"正在从 {localIp} 连接 {targetIp}:44818，RPI {rpi} ms。由本程序去连控制柜。",
        $"{localIp} から {targetIp}:44818 へ接続しています。RPI {rpi} ms。このプログラムから制御盤へ接続します。");

    public static string ConnectCancelled => Pick("连接过程被取消。", "接続がキャンセルされました。");

    public static string SessionReady => Pick(
        "会话和 ForwardOpen 已建立。DI 会按周期发出，DO 收到第一包后点亮。",
        "セッションと ForwardOpen が確立しました。DI は周期送信され、DO は最初のパケット受信後に点灯します。");

    public static string Disconnected => Pick("已断开。", "切断しました。");

    public static string SettingsNotSaved(string message) => Pick(
        "设置没有保存：" + message,
        "設定を保存できませんでした：" + message);

    public static string DiWarningBody(int number, bool connected) => Pick(
        connected
            ? $"即将打开 DI{number:00}。这个电平会按周期发给控制柜，机器人可能因此动作。\n\n是否继续？"
            : $"即将打开 DI{number:00}。连接后这个电平会按周期发给控制柜，机器人可能因此动作。\n\n是否继续？",
        connected
            ? $"DI{number:00} をオンにします。この信号は周期的に制御盤へ送られ、ロボットが動作する可能性があります。\n\n続行しますか？"
            : $"DI{number:00} をオンにします。接続後、この信号は周期的に制御盤へ送られ、ロボットが動作する可能性があります。\n\n続行しますか？");

    public static string DiWarningTitle => Pick(
        "打开 DI - 株式会社ナレッジクロス",
        "DI オン - 株式会社ナレッジクロス");

    public static string Continue => Pick("继续", "続行");

    public static string Cancel => Pick("取消", "キャンセル");

    public static string SameSubnetMark => Pick("（同网段）", "（同一セグメント）");

    public static string ListSeparator => Pick("，", "、");

    public static string NoNic => Pick("没有找到已启用的 IPv4 网卡", "有効な IPv4 NIC がありません");

    public static string NoSameSubnet => Pick(
        "。没有与控制柜同网段的地址，请先改电脑 IP",
        "。制御盤と同じセグメントのアドレスがありません。先に PC の IP を変更してください");

    public static string UdpBound(string local) => Pick(
        $"本机 {local} 已绑定 UDP 2222。",
        $"自機 {local} で UDP 2222 をバインドしました。");

    public static string TcpConnected(string local, string robot) => Pick(
        $"TCP 已从 {local} 连到 {robot}:44818。",
        $"TCP は {local} から {robot}:44818 へ接続しました。");

    public static string SessionOk(uint session) => Pick(
        $"RegisterSession 成功，句柄 {session}。",
        $"RegisterSession 成功。ハンドル {session}。");

    public static string IoStarted => Pick(
        "I/O 已启动。DI 和 AI 按周期发出，DO 和 AO 按当前 EDS 的位置读取。",
        "I/O を開始しました。DI と AI は周期送信し、DO と AO は現在の EDS の位置から読みます。");

    public static string OwnedByOther => Pick(
        "控制柜已经被别的主站占着。参照工具若还显示「I/O 正常」，先在那边点断开，再连本程序。",
        "制御盤は別のマスタが使用中です。参照ツールが「I/O 正常」なら、先にそちらを切断してから接続してください。");

    public static string PortRefused => Pick(
        "控制柜拒绝了 44818。请确认 Zu App 里 Ethernet/IP 已使能，并且 IP 是控制柜自己的地址。",
        "制御盤が 44818 を拒否しました。Zu App で Ethernet/IP が有効か、IP が制御盤自身のものかを確認してください。");

    public static string UdpInUse => Pick(
        "本机 UDP 2222 已被占用。参照工具如果还开着，先在那边断开，它也占着这个端口。",
        "自機の UDP 2222 は使用中です。参照ツールが開いている場合は、先に切断してください。同じポートを使っています。");

    public static string RejectedO2T => Pick(
        "控制柜拒绝了 O→T 长度（295 / 0x0127）。",
        "制御盤が O→T 長さを拒否しました（295 / 0x0127）。");

    public static string RejectedT2O => Pick(
        "控制柜拒绝了 T→O 长度（296 / 0x0128）。",
        "制御盤が T→O 長さを拒否しました（296 / 0x0128）。");

    public static string TryOpen(string kind, int o2t, int t2o) => Pick(
        $"尝试 {kind}，O→T {o2t} 字节，T→O {t2o} 字节。",
        $"試行 {kind}、O→T {o2t} バイト、T→O {t2o} バイト。");

    public static string RejectedLine(string message) => Pick($"  拒绝：{message}", $"  拒否：{message}");

    public static string AlreadyOwned => Pick(
        "控制柜已经有主站连着。请先断开参照工具。",
        "制御盤は既に別のマスタが接続中です。先に参照ツールを切断してください。");

    public static string MissingConnectionId => Pick(
        "ForwardOpen 成功应答里没有连接号。",
        "ForwardOpen の成功応答に接続 ID がありません。");

    public static string O2TAddress(string address, int port) => Pick(
        $"  控制柜 O→T 地址 {address}:{port}。",
        $"  制御盤 O→T アドレス {address}:{port}。");

    public static string WrongT2OPort(int requested, int bound) => Pick(
        $"控制柜要求 T→O 端口 {requested}，本程序绑的是 {bound}。",
        $"制御盤は T→O ポート {requested} を要求しています。このプログラムは {bound} にバインドしています。");

    public static string NoMulticastAddress => Pick(
        "  组播应答里没有 239 段地址，关闭后试下一种。",
        "  マルチキャスト応答に 239 帯のアドレスがありません。閉じて次を試します。");

    public static string JoinedMulticast(string local, string group) => Pick(
        $"  已在 {local} 加入组播 {group}。",
        $"  {local} でマルチキャスト {group} に参加しました。");

    public static string JoinMulticastFailed(string message) => Pick(
        $"  加入组播失败：{message}。这次是组播连接，可能收不到 DO。",
        $"  マルチキャスト参加に失敗しました：{message}。今回はマルチキャスト接続のため、DO を受信できない可能性があります。");

    public static string ForwardOpenOk(uint o2tId, uint t2oId, string kind, int o2t, int t2o) => Pick(
        $"ForwardOpen 成功。O→T 连接号 {o2tId:X8}，T→O 连接号 {t2oId:X8}，{kind} {o2t}/{t2o}。",
        $"ForwardOpen 成功。O→T 接続 ID {o2tId:X8}、T→O 接続 ID {t2oId:X8}、{kind} {o2t}/{t2o}。");

    public static string AllRejected => Pick(
        "六种连接组合都被拒绝。",
        "6 種類の接続の組合せがすべて拒否されました。");

    public static string NotIpv4 => Pick("控制柜 IP 不是 IPv4。", "制御盤 IP が IPv4 ではありません。");

    public static string PickLocalFirst => Pick("请先选择本机网卡 IP。", "先に自機 NIC の IP を選択してください。");

    public static string AlreadyConnected => Pick("已经连着。", "既に接続しています。");

    public static string ConnectCancelledEx => Pick("连接已取消。", "接続がキャンセルされました。");

    public static string RegisterShort => Pick("RegisterSession 应答太短。", "RegisterSession 応答が短すぎます。");

    public static string BadEncapVersion(int version) => Pick(
        $"控制柜封装版本是 {version}，不是 1。",
        $"制御盤のカプセル化バージョンは {version} です。1 ではありません。");

    public static string IdentityMissing => Pick(
        "Identity 没读到，继续尝试 ForwardOpen。",
        "Identity を読めませんでした。ForwardOpen を続行します。");

    public static string IdentityJaka => Pick(
        "Identity 厂商号 1679，是 JAKA。",
        "Identity ベンダ ID 1679、JAKA です。");

    public static string IdentityOther(int vendor) => Pick(
        $"Identity 厂商号 {vendor}，不是 EDS 里的 1679，仍继续连接。",
        $"Identity ベンダ ID {vendor}。EDS の 1679 ではありませんが、接続を続行します。");

    public static string SendRrShort => Pick("SendRRData 应答太短。", "SendRRData 応答が短すぎます。");

    public static string NoCipData => Pick("应答里没有 CIP 数据。", "応答に CIP データがありません。");

    public static string TcpNotOpen => Pick("TCP 还没连上。", "TCP はまだ接続していません。");

    public static string EncapStatus(uint status, ushort command) => Pick(
        $"封装状态 {status}，命令 0x{command:X4}。",
        $"カプセル化ステータス {status}、コマンド 0x{command:X4}。");

    public static string TcpClosed => Pick("控制柜关掉了 TCP。", "制御盤が TCP を閉じました。");

    public static string CipStatus(byte general, int extended) => Pick(
        $"CIP 状态 {general}，扩展 0x{extended:X4}。",
        $"CIP ステータス {general}、拡張 0x{extended:X4}。");
}
