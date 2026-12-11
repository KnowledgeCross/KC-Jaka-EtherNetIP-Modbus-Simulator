# JAKA EtherNet/IP & Modbus Simulator

[中文](#中文) · [日本語](#日本語)

---

## 中文

Windows 上的节卡控制柜模拟器。电脑充当 PLC：写 DI / AI，读 DO / AO。界面可以在中文和日文之间切换。

同一时间只连接一种协议。

| 协议 | 本程序 | 控制柜 |
|---|---|---|
| EtherNet/IP | 扫描器（主站） | 适配器（从站）。控制柜不会来连本程序 |
| Modbus TCP 主站 | 主站，去连控制柜 | 从站 |
| Modbus TCP 从站 | 从站，在本机等待 | 主站，由控制柜来连 |

写入会发给机器人，设备可能动作。先在安全状态下确认地址，再打开某一路。

### 直接下载

Windows 64 位可以直接用，不必安装 .NET。打开 [Releases](https://github.com/KnowledgeCross/KC-Jaka-EtherNetIP-Modbus-Simulator/releases/latest)，下载 `JakaEipSimulator.exe`，双击运行。

### 环境

- Windows 64 位
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### 编译

在本目录执行：

```powershell
dotnet build JakaEipSimulator.sln -c Release
```

生成一个不依赖本机安装 .NET 的程序：

```powershell
dotnet publish JakaEipSimulator\JakaEipSimulator.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
```

程序在 `JakaEipSimulator\bin\Release\net8.0-windows\win-x64\publish\JakaEipSimulator.exe`。

### EtherNet/IP

控制柜在 Zu App 中使能 Ethernet/IP，重启到状态「未成功连接主站」。网线插在控制柜的总线口，电脑网卡和柜体在同一网段。点连接之前线要插好。

默认参数来自柜体 EDS（`JAKA_CAB.eds`，修订 1.4）：

- TCP 44818，UDP 2222
- 配置实例 102，输出实例 100，输入实例 101
- 应用数据各 492 字节
- DI 1–64 在写出数据的字节 0–7，bit0 是 DI1
- DO 1–64 在读回数据的字节 288–295，bit0 是 DO1
- AI / AO 各 48 路：1–24 为 32 位整数，25–48 为浮点
- 周期默认 20 ms，允许 2–1000 ms

独占连接同时只能有一个主站。另一个扫描器还连着时，本程序会报「已经有主站」。端口 44818 被拒绝时，先看柜体的 EtherNet/IP 是否已使能，以及填的 IP 是不是总线口地址。

### Modbus TCP

地址按节卡 App 1.7.2 手册附录四，数字是协议地址，从 0 起算。

主站去连控制柜：

- DI：线圈 40 起，128 路，功能码 15
- DO：离散输入 8 起，128 路，功能码 02
- AI：保持寄存器 100 起，功能码 16
- AO：输入寄存器 96 起，功能码 04
- 模拟量 1–16 为无符号整数，17–32 为有符号整数，33–64 为浮点。浮点占两个寄存器，高字在前

从站在本机监听，默认端口 502、站号 1。控制柜扩展 I/O 的起始地址要和界面一致。一个扩展模块最多 64 路数字量和 32 路模拟量。

### 说明

节卡、JAKA 是其权利人的名称。`JAKA_CAB.eds` 是柜体的设备描述，放在这里是为了让扫描器按该描述建连。本仓库与节卡没有隶属关系。

代码使用 MIT 许可证，见 [LICENSE](LICENSE)。

---

## 日本語

Windows 上の JAKA 制御盤シミュレータです。PC が PLC の役割を持ち、DI / AI を書き、DO / AO を読みます。画面は中国語と日本語を切り替えられます。

同時に接続するプロトコルは 1 種類だけです。

| プロトコル | このプログラム | 制御盤 |
|---|---|---|
| EtherNet/IP | スキャナ（マスタ） | アダプタ（スレーブ）。制御盤からこちらへ接続しに来ることはありません |
| Modbus TCP マスタ | マスタ。制御盤へ接続します | スレーブ |
| Modbus TCP スレーブ | スレーブ。この PC で待受します | マスタ。制御盤から接続します |

書き込みはロボットへ送られ、装置が動作する可能性があります。安全な状態でアドレスを確認してから、点をオンにしてください。

### ダウンロード

Windows 64 ビットなら、.NET を入れずに使えます。[Releases](https://github.com/KnowledgeCross/KC-Jaka-EtherNetIP-Modbus-Simulator/releases/latest) から `JakaEipSimulator.exe` をダウンロードし、ダブルクリックで起動します。

### 環境

- Windows 64 ビット
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### ビルド

このディレクトリで実行します。

```powershell
dotnet build JakaEipSimulator.sln -c Release
```

.NET のインストールが不要な単一実行ファイルを作る場合：

```powershell
dotnet publish JakaEipSimulator\JakaEipSimulator.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
```

実行ファイルは `JakaEipSimulator\bin\Release\net8.0-windows\win-x64\publish\JakaEipSimulator.exe` です。

### EtherNet/IP

制御盤の Zu App で Ethernet/IP を有効にし、状態が「未成功连接主站」（マスタ未接続）になるまで再起動します。ケーブルは制御盤のバス用ポートに接続し、PC の NIC と制御盤を同じセグメントにします。接続ボタンを押す前に、ケーブルを挿しておきます。

既定値は制御盤の EDS（`JAKA_CAB.eds`、リビジョン 1.4）に従います。

- TCP 44818、UDP 2222
- コンフィグレーション インスタンス 102、出力インスタンス 100、入力インスタンス 101
- アプリケーションデータは各 492 バイト
- DI 1–64 は送信データのバイト 0–7。bit0 が DI1
- DO 1–64 は受信データのバイト 288–295。bit0 が DO1
- AI / AO は各 48 点。1–24 は 32 ビット整数、25–48 は浮動小数
- 周期の既定値は 20 ms。許容範囲は 2–1000 ms

排他接続のマスタは同時に 1 台だけです。別のスキャナが接続中のときは「すでにマスタが接続しています」と出ます。ポート 44818 が拒否されたときは、制御盤の EtherNet/IP が有効か、入力した IP がバス用ポートのアドレスかを確認します。

### Modbus TCP

アドレスは JAKA App 1.7.2 マニュアル付録四に従います。数値はプロトコルアドレスで、0 から数えます。

マスタとして制御盤へ接続する場合：

- DI：コイル 40 から 128 点、機能コード 15
- DO：ディスクリート入力 8 から 128 点、機能コード 02
- AI：保持レジスタ 100 から、機能コード 16
- AO：入力レジスタ 96 から、機能コード 04
- アナログ 1–16 は符号なし整数、17–32 は符号付き整数、33–64 は浮動小数。浮動小数はレジスタ 2 個で、上位ワードが先です

スレーブは PC で待受します。既定はポート 502、ユニット番号 1 です。制御盤の拡張 I/O の開始アドレスを画面と合わせます。拡張モジュール 1 台は、デジタル 64 点、アナログ 32 点までです。

### 注記

JAKA の名称は権利者に帰属します。`JAKA_CAB.eds` は制御盤のデバイス記述で、その記述に合わせて接続するために同梱しています。このリポジトリは JAKA の所属ではありません。

コードは MIT ライセンスです。[LICENSE](LICENSE) を参照してください。
