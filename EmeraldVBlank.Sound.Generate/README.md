# EmeraldVBlank.Sound.Generate

> [!NOTE]
> これはclaudeが書いたドキュメントです。

`EmeraldVBlank.Sound` が使うテーブル（`Tables/<曲番号>.bin` と `Tables/<曲番号>-outdoor.bin`）を作る。ROMのサウンド処理を実行し、個体生成の直前から6回分のサウンド処理について、サイクル数と音のDMAによる遅れを測定する。

ライブラリからは参照されない。テーブルを作り直すときだけ使う。ROMはリポジトリに含めず、実行するときにパスを渡す。

曲が同じでも、屋内と屋外では、鳴き声の始まりから個体生成までの長さが違う。屋内用が `<曲番号>`、屋外用が `<曲番号>-outdoor` で、これをテーブル名と呼ぶ。コマンドにはテーブル名を渡す。

`.bin` の仕様は [TableFormat.md](TableFormat.md) にある。

## 手順

このフォルダで実行する。以下、`generate` は `bin/Release/net10.0/EmeraldVBlank.Sound.Generate` を指す。

    dotnet build -c Release
    generate measure <ROM> 366
    generate pack 366 ../EmeraldVBlank.Sound/Tables/366.bin
    dotnet build -c Release
    generate verify <ROM> 366 20
    dotnet test ../EmeraldVBlank.Sound.Tests

1. `measure`: 測定する。φ（消費数+40）200個ごとに `work/<テーブル名>/` へ保存するので、途中で止めても続きから始まる。始まりと終わりのφを付けると、その範囲だけを測定する。範囲を分ければ同時に実行できる。
2. `pack`: 測定結果を1つの `.bin` にまとめる。中身が今のファイルと同じなら書き込まない。
3. `verify`: φを無作為に選び、高速化を省いた計算で測定し直して `.bin` と比べる。テーブルは `EmeraldVBlank.Sound` に埋め込まれるので、先にビルドし直す。4つ目の引数で最大のφを変えられる。1周期より先のφを指定すると、繰り返しも確認できる。

プログラムを変えると、前の途中結果は使えない。`work/<テーブル名>/` を消してから測定する。

4コアの小型機で、2つのプロセスを同時に実行して測定にかかった時間は、432が約40秒、366が約2分20秒、429が2つに分けてそれぞれ約10分10秒。

## 検算

`verify` と `EmeraldVBlank.Sound.Tests` では、見つかる誤りが違う。

- `verify` は、カウンタの統合、状態の正規化、チャンネルごとのミキシング結果の記憶、1サンプルごとのループの省略、区間ごとの結果の記憶を使わない。この5つの誤りを見つけられる。命令の実行と時間の計算は `measure` と同じコードなので、その誤りは見つからない。
- `EmeraldVBlank.Sound.Tests` の `Data/sounds.csv` は、このプロジェクトとは別のCPUの実装で計算した期待値で、命令の実行とサイクル数の誤りを見つけられる。DMAの遅れは、同じ規則で計算している。366・429・432の屋内用は317個の条件、ほかの23個のテーブルは10個ずつの条件がある。期待値を作るプログラムは、このリポジトリには無い。

## 曲を増やす

1. `EmeraldVBlank.Sound` の `Song` に曲を足す。
2. `SongSettings` に設定を足す。`LoopStart` と `Period` は仮の値でよい。
3. `generate loop <ROM> <テーブル名> 300000` で、BGMが前と同じ状態に戻る更新の番号と周期を調べる。`Period` は周期、`LoopStart` は「更新の番号 + 最初に音を鳴らす操作の更新」以上にする。最初に音を鳴らす操作は、`HasMenuSounds` の曲では決定音の271、それ以外では鳴き声（屋内156、屋外146）。
4. 上の手順で測定する。

`SongSettings` の値の意味は次のとおり。

- `Start`: 測定する最初のφ
- `LoopStart`、`Period`: 繰り返しの始まりのφと周期。測定するのは `LoopStart + Period - 1` まで
- `Place`: 屋内か屋外か。マップヘッダの+23の種類が1・2・3・5・6なら屋外、4・8なら屋内。トウカのもり・デコボコさんどう・おくりびやまの外と頂上・サファリゾーン・水中は屋外になる
- `VBlankPatterns`: 個体生成の直前のVBlankの処理の長さの組み合わせ。音のDMAが入りうる範囲がこれで決まる
  - `MaxObjects`: 近くにある岩とどうぐの最大の数。画像の転送が個体生成の直前に重なるのは、タイルのアニメーションのカウンタが233のときだけなので、それ以外の場所では0
  - `IsDark`: 暗い場所
  - `IsSurfing`: なみのり中。なみのりの画像512バイトが転送される
  - `TileCycles`: タイルのアニメーションの画像の転送にかかるサイクル数。1件につき「バイト数×1.5+54」で、最初の1件だけ14多い
- `HasMenuSounds`: メニューの決定音を計算に入れる。決定音がBGMの同じチャンネルの音に影響する432と543だけに要る

## 前提

次の値を変えると、測定結果が変わる。

- あまいかおりを使うのはトロピウス。鳴き声は、屋内では個体生成の156更新前、屋外では146更新前、あまいかおりの効果音は93更新前に始まる（`SoundDriver`）。
- 雨と雷の効果音は計算に入れていない。雨が降っているときは、テーブルの値と一致しない。
- タイルのアニメーションのカウンタは、メニューからフィールドに戻ると0に戻り、個体生成の直前には決まった値になる。値は、屋内の天候0では233、天候6では228、天候11では227、屋外では220・221・226のどれか、水中では200。
- 音のDMAが入りうる範囲は、VBlank割り込みの処理の長さから決めている（`DmaRanges`）。範囲に入っていない位置の遅れを求めると、`SoundFrame` が例外を投げる。場所を増やしたり、`VBlankPatterns` を変えたりしたときは、測定し直す。

## ファイル

- `Program.cs`: コマンド
- `SongSettings.cs`: 曲ごとの設定
- `UpdateSimulator.cs`: BGMを1更新ずつ進め、同じ状態になったカウンタをまとめて測定する。続けて同じ記憶を使えるように、16個のφを、曲の位置をそろえて並行に進める
- `SoundDriver.cs`: ROMのサウンド処理の呼び出し
- `Cpu.cs`、`GbaMemory.cs`、`WritableArea.cs`: 命令の実行とメモリ
- `SegmentMemo.cs`、`AccessLog.cs`、`CpuState.cs`: ミキシングの前までの処理の、区間ごとの結果の記憶。CPUの状態と、読み込んだメモリの値が前と同じなら、命令を実行せずに前の結果を書き込む。曲ごとの区間が一致しなければ、中をトラックごとに分けて同じことをする
- `Mixer.cs`、`ICpuClock.cs`、`MixerClock.cs`: ミキシングの実行とサイクル数。`measure` ではチャンネルごとに実行し、1サンプルごとのループはサイクル数と再生位置だけを計算する
- `TimingRecorder.cs`、`TimingEvent.cs`: ミキシングの前までの、時間に関わる出来事の記録
- `SoundTimer.cs`、`PrefetchState.cs`、`PrefetchTable.cs`、`DmaRanges.cs`: 記録した出来事から、サイクル数とDMAの遅れを求める
- `MeasurementStore.cs`、`TableRow.cs`: 途中結果
- `TableWriter.cs`、`IndexedSet.cs`: `.bin` の書き込み
- `Verifier.cs`: 検算
