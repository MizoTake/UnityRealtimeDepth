# Unity Native Plugin＋UPM配布の設計案

## 設計の結論

初期版は、次の構成が最も現実的です。

* **対象**：Windows x64、NVIDIA GPU、Direct3D 11
* **Unity**：2022.3 LTSとUnity 6
* **推論**：TensorRT FP16
* **モデル**：DepthART Relative Smallの448系プロファイル
* **Unity⇔CUDA連携**：D3D11 `GraphicsBuffer` のCUDA Interop
* **UPM本体**：C#、ComputeShader、小さなブートストラップDLLだけ
* **モデル・TensorRTバックエンド・ビルダー**：セットアップ画面から取得
* **TensorRTエンジン**：セットアップしたPC上で生成
* **公開インターフェース**：高レベルComponent API、公開C# API、安定C ABI
* **サンプル**：Webカメラまたは任意のTextureを入力し、深度・法線・リライティング結果を表示

最終的な導入体験は次の形です。

```text
UPMでパッケージ追加
    ↓
コンパイル後にセットアップ画面が自動表示
    ↓
「Recommended Setup」を押す
    ↓
PC・GPU・Graphics API診断
    ↓
ライセンス表示
    ↓
モデル・ネイティブランタイムをダウンロード
    ↓
SHA-256検証
    ↓
現在のGPU向けTensorRTエンジンを生成
    ↓
自己診断
    ↓
Quick StartサンプルをAssetsへインポート
    ↓
サンプルシーンを開く
    ↓
Playで動作
```

UPMは`Samples~`以下にサンプルを格納でき、Package Manager APIから検索・インポートできます。インポート先は`Assets/Samples/...`として取得できるため、セットアップ完了後にサンプルシーンを自動で開けます。([Unity Documentation][1])

---

## 1. 初期版のサポート範囲

| 項目              | 初期版                                        |
| --------------- | ------------------------------------------ |
| OS              | Windows 10/11 x64                          |
| GPU             | NVIDIA GPU、RTX推奨                           |
| Graphics API    | Direct3D 11                                |
| Unity           | 2022.3 LTS、Unity 6                         |
| Editor          | Windows Editor                             |
| Player          | Windows Standalone x64                     |
| 推論バックエンド        | TensorRT FP16                              |
| 標準モデル           | DepthART Relative Small 448系               |
| 入力              | 任意のUnity `Texture`                         |
| 出力              | Raw Depth、安定化Depth、推定Normal、Relit Texture  |
| Render Pipeline | Coreは非依存、URP連携を条件付きで同梱                     |
| DeckLink        | Coreとは疎結合。AVPro DeckLink側のTextureを公開APIへ渡す |
| D3D12           | 初期版では非対応、後続対応                              |
| AMD／Intel GPU   | 初期版では非対応                                   |
| macOS           | 初期版では非対応                                   |

DepthARTには相対深度とメートル単位のMetricモデルがあります。相対深度は距離メートルとして扱えず、Metricモデルには元画像に対応するカメラ内部パラメータが必要です。そのため、最初のサンプルはカメラ情報なしで扱えるRelativeモデルを標準にします。([GitHub][2])

---

## 2. GPU処理アーキテクチャ

### 全体パイプライン

```text
DeckLink / WebCam / RenderTexture / Video Texture
                         │
                         ▼
              Unity Preprocess.compute
        ・クロップ／レターボックス
        ・リサイズ
        ・RGB順序変換
        ・正規化
        ・FP16 NCHWへ変換
                         │
                         ▼
          Input GraphicsBuffer（D3D11 Buffer）
                         │
                         ▼
       CommandBuffer.IssuePluginEventAndData
                         │
                         ▼
               DepthRelightUnity.dll
        ・D3D11 BufferをCUDAへ登録／Map
        ・TensorRT enqueueV3
        ・Output Bufferへ直接推論結果を書き込み
        ・CUDA Unmap
                         │
                         ▼
         Output GraphicsBuffer（FP16／FP32）
                         │
                         ▼
              Unity Postprocess.compute
        ・モデル出力変換
        ・時間方向安定化
        ・元解像度へアップサンプリング
        ・深度から推定法線生成
        ・リライティング
                         │
                         ▼
     DepthTexture / NormalTexture / RelitTexture
```

Unity側のソースTexture自体をネイティブへ直接渡すのではなく、Unity ComputeShaderで固定レイアウトの`GraphicsBuffer`へ変換します。これにより、DeckLinkのBGRA、通常のRGBA、sRGB、HDR RenderTextureなど入力形式の違いをUnity側で吸収できます。

CUDAはD3D11のバッファやテクスチャを`cudaGraphicsD3D11RegisterResource`で登録できるため、同じGPUリソースをUnityとCUDAの間で共有できます。これにより、CPUへの画像ReadbackやCPUからの再Uploadを行わない構成にできます。([NVIDIA Docs][3])

Unity Native Pluginは`UnityPluginLoad`／`UnityPluginUnload`、`IUnityGraphics`、Graphics Device Eventを使ってUnityのレンダリングデバイスと連携します。実際の推論命令は`CommandBuffer.IssuePluginEventAndData`からレンダースレッドへ投入します。([Unity Documentation][4])

### GraphicsBufferを境界にする理由

Textureを直接CUDAへ渡す構成より、次の利点があります。

* TensorRTの入力・出力ポインタとしてそのまま利用しやすい
* Texture FormatごとのCUDA Surface処理を減らせる
* NCHW／NHWC、FP16／FP32を明示的に管理できる
* 任意解像度の入力Textureから、モデル固定サイズへの変換をUnity ComputeShader側で行える
* 推論結果を一度Textureにコピーせず、ComputeShaderからBufferを直接読める
* D3D12対応時にも、公開C# APIを変更せず内部だけ差し替えやすい

---

## 3. UPMパッケージ構成

パッケージ名は仮に`com.company.depth-relighting`とします。

```text
com.company.depth-relighting/
├── package.json
├── README.md
├── CHANGELOG.md
├── LICENSE.md
├── Third Party Notices.md
│
├── Runtime/
│   ├── Core/
│   │   ├── DepthRuntime.cs
│   │   ├── DepthSession.cs
│   │   ├── DepthSessionOptions.cs
│   │   ├── DepthFrameInput.cs
│   │   ├── DepthFrameInfo.cs
│   │   ├── DepthRuntimeStats.cs
│   │   ├── DepthResult.cs
│   │   └── ITextureFrameSource.cs
│   │
│   ├── Components/
│   │   ├── DepthEstimatorBehaviour.cs
│   │   ├── DepthRelightBehaviour.cs
│   │   └── TextureFrameSourceBehaviour.cs
│   │
│   ├── Native/
│   │   ├── NativeMethods.cs
│   │   ├── NativeCommandQueue.cs
│   │   ├── NativeSession.cs
│   │   └── NativeErrorMapper.cs
│   │
│   ├── Rendering/
│   │   ├── Preprocess.compute
│   │   ├── Postprocess.compute
│   │   ├── DepthTemporalFilter.compute
│   │   ├── DepthToNormal.compute
│   │   └── DepthRelight.compute
│   │
│   ├── URP/
│   │   ├── DepthRelightRendererFeature.cs
│   │   ├── DepthRelightRenderPass.cs
│   │   └── Company.DepthRelighting.URP.asmdef
│   │
│   ├── Plugins/
│   │   └── Windows/
│   │       └── x86_64/
│   │           └── DepthRelightUnity.dll
│   │
│   └── Company.DepthRelighting.Runtime.asmdef
│
├── Editor/
│   ├── Setup/
│   │   ├── SetupBootstrap.cs
│   │   ├── SetupWindow.cs
│   │   ├── SetupStateMachine.cs
│   │   ├── SystemDiagnostics.cs
│   │   ├── ArtifactDownloader.cs
│   │   ├── ArtifactVerifier.cs
│   │   ├── EngineBuilderProcess.cs
│   │   ├── RuntimeSelfTest.cs
│   │   └── SampleInstaller.cs
│   │
│   ├── Settings/
│   │   ├── DepthProjectSettings.cs
│   │   ├── DepthUserSettings.cs
│   │   └── DepthSettingsProvider.cs
│   │
│   ├── Build/
│   │   ├── DepthBuildProcessor.cs
│   │   └── DepthBuildValidator.cs
│   │
│   └── Company.DepthRelighting.Editor.asmdef
│
├── Samples~/
│   ├── Quick Start/
│   ├── Public API/
│   └── URP Relighting/
│
├── Documentation~/
│   ├── index.md
│   ├── setup.md
│   ├── public-api.md
│   ├── decklink-integration.md
│   └── native-api.md
│
└── Tests/
    ├── Editor/
    └── Runtime/
```

`package.json`は概ね次の形です。

```json
{
  "name": "com.company.depth-relighting",
  "version": "0.1.0",
  "displayName": "Realtime Depth Relighting",
  "description": "Realtime monocular depth estimation and relighting for Unity.",
  "unity": "2022.3",
  "keywords": [
    "depth",
    "relighting",
    "tensorrt",
    "cuda",
    "realtime"
  ],
  "samples": [
    {
      "displayName": "Quick Start",
      "description": "WebCam or test image depth and relighting sample.",
      "path": "Samples~/Quick Start"
    },
    {
      "displayName": "Public API",
      "description": "Texture input and CommandBuffer API sample.",
      "path": "Samples~/Public API"
    },
    {
      "displayName": "URP Relighting",
      "description": "URP renderer integration sample.",
      "path": "Samples~/URP Relighting"
    }
  ]
}
```

CoreからURPへのハード依存は持たせません。URP用asmdefでは、`com.unity.render-pipelines.universal`に対するVersion DefineとDefine Constraintを使用し、URPが存在するときだけURPアセンブリをコンパイルします。Unityはパッケージの有無やバージョンに基づいてアセンブリを条件付きで含められます。([Unity Documentation][5])

---

## 4. ネイティブ側の分割

### 4.1 `DepthRelightUnity.dll`

UPMに直接含める、小さくて依存の少ないDLLです。

役割は次に限定します。

* `UnityPluginLoad`／`UnityPluginUnload`
* `IUnityGraphicsD3D11`からD3D11 Deviceを取得
* Graphics Device Initialize／Shutdown／Reset対応
* UnityからのP/Invoke受付
* Render Event受付
* Backend DLLの安全な動的ロード
* セッションHandle管理
* ログ／エラーキュー
* ABIバージョン管理

このDLLはTensorRT DLLをリンク時依存にしません。TensorRT未セットアップでもUnity Editorにロードでき、セットアップ画面を開ける必要があるためです。

### 4.2 `DepthRelightTensorRT.dll`

セットアップ時に取得する推論バックエンドです。

```text
DepthRelightTensorRT.dll
├── TensorRT Runtime Adapter
├── CUDA-D3D11 Interop
├── TensorRT Engine Loader
├── Execution Context Pool
├── SelectiveScan IPluginV3
├── CUDA Events / Profiler
└── Device Compatibility Validator
```

ブートストラップDLLから絶対パスを指定してロードします。WindowsのDLL検索パスへ無制限に追加せず、対象ディレクトリに限定して依存DLLを解決します。

### 4.3 `DepthRelightEngineBuilder.exe`

TensorRTエンジン生成をUnity Editorプロセス内で行わず、別プロセスにします。

理由は次のとおりです。

* TensorRT BuilderやONNX ParserのクラッシュからUnity Editorを隔離できる
* Builder用ライブラリを通常のPlayer Runtimeから分離できる
* 標準出力をJSON Linesにして進行状況を取得できる
* キャンセルや再試行を管理しやすい
* UnityのDomain ReloadやDLLロックの影響を受けにくい

実行イメージは次のとおりです。

```text
DepthRelightEngineBuilder.exe
    --model <model.onnx>
    --profile <model-profile.json>
    --precision fp16
    --output <engine.plan>
    --metadata <engine.meta.json>
    --timing-cache <timing.cache>
```

---

## 5. DepthARTのSelective Scan対応

公式DepthARTの現在のTensorRTプラグインは、

* `IPluginV2DynamicExt`
* `c10/util/Half.h`
* `at::Half`
* 7入力の`SelectiveScan`

という構成です。TensorRT 10以降では`IPluginV3`が推奨され、V2系は非推奨です。そのため、公式コードをそのままUnity Runtimeへ持ち込まず、**PyTorch依存のない純CUDA実装へ置き換える**方針にします。([GitHub][6])

実装方針は次のとおりです。

```text
SelectiveScanPluginV3
├── IPluginV3OneCore
├── IPluginV3OneBuild
├── IPluginV3OneRuntime
├── IPluginCreatorV3One
└── CUDA Kernel
```

具体的には、

* `c10::Half`／`at::Half`を使用しない
* FP16値にはCUDAの`__half`または内部の明示型を使用
* recurrence／accumulationはFP32
* TensorRT Plugin名・バージョン・Namespaceをモデル側と一致させる
* BuilderとRuntimeで同一のPlugin ABIを使用
* Plugin ABI番号をEngine Metadataへ保存
* 公式推論結果とのGolden Testを作る

とします。

ただし後述するライセンス上の理由により、公式CUDAコードをそのままコピーするのではなく、明示的に許諾された実装を使うか、権利関係を確認した上で移植する必要があります。

---

## 6. セットアップ画面

### 自動表示

パッケージのスクリプトがコンパイルされた後、次を実行します。

```csharp
[InitializeOnLoad]
internal static class SetupBootstrap
{
    static SetupBootstrap()
    {
        UnityEditor.PackageManager.Events.registeredPackages +=
            OnRegisteredPackages;

        EditorApplication.delayCall += CheckSetupRequired;
    }
}
```

`registeredPackages`はパッケージ依存関係の変更がインポート・コンパイルされた後に発火します。ただし、パッケージ自身の初回コンパイルより先にインストールイベントが終わる可能性を考慮し、イベントだけに依存せず、Domain Load後の`CheckSetupRequired`も必ず実行します。([Unity Documentation][7])

判定条件は単純なパッケージバージョンではなく、次を使用します。

```text
NeedsSetup =
    SetupSchemaが未完了
    または
    必須Artifactが存在しない
    または
    Native ABIが不一致
    または
    Engineが現在のGPUと非互換
```

ドキュメントだけが更新された場合には、セットアップ画面を再表示しません。

### セットアップ画面の表示内容

```text
Realtime Depth Relighting Setup

Environment
  [✓] Windows x64
  [✓] Direct3D 11
  [✓] NVIDIA GeForce RTX 4070
  [✓] CUDA Driver available
  [✓] Disk space
  [ ] Runtime backend
  [ ] Depth model
  [ ] TensorRT engine
  [ ] Runtime self-test

Model
  Recommended: DepthART Relative Small 448 / FP16

[ Install Recommended ]

Advanced
  [ Select Model ]
  [ Install From Offline Bundle ]
  [ Open Project Settings ]
```

完了後は次の表示にします。

```text
Setup Complete

Inference backend: Ready
Model: Ready
Engine: Compatible
Self-test: Passed
Sample: Imported

[ Open Quick Start ]
[ Open & Play ]
[ Copy Diagnostics ]
```

### セットアップ状態機械

```text
Idle
  ↓
DetectingEnvironment
  ↓
AwaitingLicense
  ↓
DownloadingManifest
  ↓
DownloadingArtifacts
  ↓
VerifyingArtifacts
  ↓
BuildingEngine
  ↓
LoadingRuntime
  ↓
RunningSelfTest
  ↓
ImportingSample
  ↓
Ready
```

各ステップは冪等にし、Unity再起動やDomain Reload後も途中から再開できるようにします。

---

## 7. Artifact管理

### 保存先

ダウンロードしたモデルやBuilderを`Assets`や`Packages`へ入れると、AssetDatabaseのインポートやUPMキャッシュの問題が発生します。そのため、次のように分離します。

```text
ProjectSettings/
└── DepthRelightArtifacts.lock.json

Library/
└── DepthRelight/
    ├── setup-state.json
    ├── artifacts/
    │   ├── models/
    │   ├── runtimes/
    │   └── builders/
    ├── engines/
    ├── timing-caches/
    └── logs/
```

### Artifact Manifest

```json
{
  "schemaVersion": 1,
  "releaseId": "2026.08.1",
  "nativeAbi": 3,
  "artifacts": [
    {
      "id": "depthart-relative-small-448-onnx",
      "version": "1",
      "kind": "model",
      "url": "https://example.invalid/model.onnx",
      "size": 0,
      "sha256": "<sha256>",
      "licenseId": "Apache-2.0"
    },
    {
      "id": "depthrelight-tensorrt-runtime-win-x64",
      "version": "1",
      "kind": "runtime",
      "url": "https://example.invalid/runtime.zip",
      "size": 0,
      "sha256": "<sha256>"
    }
  ]
}
```

実際には次を必須にします。

* HTTPS
* バージョン固定URL
* SHA-256
* Content-Length検証
* `.part`ファイルへのダウンロード
* 検証完了後のAtomic Rename
* ZIP展開時のPath Traversal防止
* Manifest署名
* ダウンロード済みファイルの再利用
* Offline Bundle対応
* 任意コードやスクリプトをダウンロード後に実行しない
* 実行バイナリはManifest署名とハッシュの両方を検証

### Lockファイル

`ProjectSettings/DepthRelightArtifacts.lock.json`には、

* モデルID
* モデルハッシュ
* Backendバージョン
* TensorRTバージョン
* Plugin ABI
* Builder設定
* 入力プロファイル

を保存します。

ローカルGPUに依存するEngineそのものは`Library`に置き、Git管理しません。

---

## 8. TensorRTエンジンの扱い

TensorRTのPlanは、TensorRTバージョンやGPUのCompute Capabilityが違うとロードできない場合があります。同じCompute Capabilityでも別GPUモデル間の流用は推奨されていません。DepthART公式もTensorRTエンジンをデバイス依存の生成物として扱い、配布していません。([GitHub][2])

したがって、Engine Cache Keyを次の組み合わせから生成します。

```text
SHA256(
    ModelSHA256
  + BackendID
  + TensorRTFullVersion
  + PluginABI
  + GPUAdapterLUID
  + CUDAComputeCapability
  + Precision
  + InputShape
  + BuilderFlags
)
```

Engine Metadataは次のようにします。

```json
{
  "schemaVersion": 1,
  "modelId": "depthart.relative.small.448",
  "modelSha256": "<sha256>",
  "backendId": "tensorrt",
  "tensorRtVersion": "<full-version>",
  "pluginAbi": 3,
  "gpuName": "NVIDIA GeForce RTX 4070",
  "gpuLuid": "<adapter-luid>",
  "computeCapability": "<major.minor>",
  "precision": "fp16",
  "inputShape": [1, 3, 448, 448],
  "engineSha256": "<sha256>"
}
```

入力Shapeについてはモデルプロファイルから取得し、Unityコードへ448×448を直書きしません。DepthARTのリリースには複数解像度・複数タスクがあるため、モデル追加時にも同じRuntime APIを維持します。([GitHub][2])

---

## 9. 公開C# API

ここでいう外部APIは、まず次の2層とします。

1. 他のUnityコードから利用する公開C# API
2. 他のNative Pluginからも利用できる安定C ABI

映像をHTTPで送るREST APIは、GPU Textureを毎フレーム転送する今回の用途には含めません。

### Runtime API

```csharp
namespace Company.DepthRelighting
{
    public static class DepthRuntime
    {
        public static DepthRuntimeStatus Status { get; }

        // ネットワークアクセスは行わない。
        // セットアップ済みArtifactをロードするだけ。
        public static Task InitializeAsync(
            CancellationToken cancellationToken = default);

        public static DepthSession CreateSession(
            DepthSessionOptions options);

        public static void Shutdown();
    }
}
```

### Session API

```csharp
public sealed class DepthSession : IDisposable
{
    public DepthSessionState State { get; }

    // モデルの生出力をTexture化したもの
    public RenderTexture RawDepthTexture { get; }

    // 時間安定化・アップサンプリング後
    public RenderTexture DepthTexture { get; }

    // 深度から推定した法線
    public RenderTexture NormalTexture { get; }

    public DepthFrameInfo LatestFrame { get; }
    public DepthRuntimeStats Stats { get; }

    public DepthSubmitResult Enqueue(
        CommandBuffer commandBuffer,
        Texture source,
        in DepthFrameInput frameInput);

    public bool TryGetLatestFrame(out DepthFrameInfo frame);

    public void ResetHistory();

    public void Dispose();
}
```

### Options

```csharp
[Serializable]
public sealed class DepthSessionOptions
{
    public string ModelId = "depthart.relative.small.448";

    public DepthPrecision Precision = DepthPrecision.Fp16;

    public DepthExecutionMode ExecutionMode =
        DepthExecutionMode.SynchronousSameFrame;

    public DepthScheduleMode ScheduleMode =
        DepthScheduleMode.LatestFrameWins;

    public float TargetInferenceRate = 59.94f;

    public DepthOutputMode OutputMode =
        DepthOutputMode.StabilizedRelative;

    public DepthTemporalSettings Temporal =
        DepthTemporalSettings.Default;
}
```

### Frame入力

```csharp
public readonly struct DepthFrameInput
{
    public readonly ulong FrameId;
    public readonly double TimestampSeconds;
    public readonly Rect SourceUv;

    public readonly bool HasCameraIntrinsics;
    public readonly DepthCameraIntrinsics CameraIntrinsics;

    public DepthFrameInput(
        ulong frameId,
        double timestampSeconds,
        Rect sourceUv,
        bool hasCameraIntrinsics = false,
        DepthCameraIntrinsics cameraIntrinsics = default)
    {
        FrameId = frameId;
        TimestampSeconds = timestampSeconds;
        SourceUv = sourceUv;
        HasCameraIntrinsics = hasCameraIntrinsics;
        CameraIntrinsics = cameraIntrinsics;
    }
}
```

`FrameId`と`TimestampSeconds`は必須に近い扱いにします。DeckLink入力のフレーム番号やキャプチャー時刻を引き継げるため、あとから映像・FreeD・CGとの遅延調整に利用できます。

### 利用例

```csharp
await DepthRuntime.InitializeAsync(cancellationToken);

_session = DepthRuntime.CreateSession(
    new DepthSessionOptions
    {
        ModelId = "depthart.relative.small.448",
        Precision = DepthPrecision.Fp16,
        ScheduleMode = DepthScheduleMode.LatestFrameWins
    });

_commandBuffer.Clear();

var input = new DepthFrameInput(
    frameId: videoFrameId,
    timestampSeconds: videoTimestamp,
    sourceUv: new Rect(0, 0, 1, 1));

var result = _session.Enqueue(
    _commandBuffer,
    deckLinkTexture,
    input);

Graphics.ExecuteCommandBuffer(_commandBuffer);

relightMaterial.SetTexture(
    "_DepthTexture",
    _session.DepthTexture);
```

### Texture Source Adapter

DeckLink、WebCam、VideoPlayerなどを統一するため、次のインターフェースも用意します。

```csharp
public interface ITextureFrameSource
{
    bool TryGetFrame(out TextureFrame frame);
}

public readonly struct TextureFrame
{
    public readonly Texture Texture;
    public readonly ulong FrameId;
    public readonly double TimestampSeconds;
    public readonly TextureColorEncoding ColorEncoding;
}
```

CoreはAVPro DeckLinkを参照しません。AVPro DeckLink用Adapterが、その時点の出力Textureとタイムスタンプを`TextureFrame`へ変換します。

---

## 10. Component API

コードを書かなくても動かせる層です。

### `DepthEstimatorBehaviour`

```text
DepthEstimatorBehaviour
├── Source Mode
│   ├── Direct Texture
│   └── Texture Frame Source
├── Model Profile
├── Precision
├── Inference Rate
├── Temporal Filter
├── Raw Depth Output
├── Stabilized Depth Output
└── Normal Output
```

公開プロパティは次の形にします。

```csharp
public Texture SourceTexture { get; set; }
public RenderTexture DepthTexture { get; }
public RenderTexture NormalTexture { get; }
public DepthFrameInfo LatestFrame { get; }
public DepthRuntimeStats Stats { get; }
```

### `DepthRelightBehaviour`

```text
DepthRelightBehaviour
├── Color Source
├── Depth Estimator
├── Light Type
├── Light Position
├── Light Direction
├── Light Color
├── Intensity
├── Radius
├── Normal Strength
├── Light Wrap
├── Temporal Response
└── Output Texture
```

相対深度から生成した法線は厳密なワールド法線ではないため、API上も`WorldNormalTexture`とは呼ばず、`EstimatedNormalTexture`または`NormalTexture`とします。

---

## 11. Render Eventとスレッド設計

### スレッドの責務

| スレッド                | 処理                                         |
| ------------------- | ------------------------------------------ |
| Unity Main Thread   | API呼び出し、状態確認、Component更新                   |
| Unity Render Thread | D3D11 Resource操作、CUDA Map、TensorRT enqueue |
| Setup Worker        | ダウンロード、ハッシュ検証                              |
| Builder Process     | ONNX Parse、TensorRT Engine Build           |
| CUDA Stream         | Preprocess後の推論、Selective Scan、出力           |

Render ThreadからManaged callbackは呼びません。

Native側は完了情報をLock-Free Queueへ積み、C#側が次の`Update`で取得します。

### Event Dataの寿命

`IssuePluginEventAndData`へ一時的なManaged Structのアドレスを渡してはいけません。Render Threadが実行するまで存続する、Unmanaged Ring Bufferを使用します。

```text
NativeCommandSlot[8]
├── Sequence
├── CommandType
├── SessionHandle
├── FrameId
├── InputBufferHandle
├── OutputBufferHandle
└── State
```

SlotはNative側から完了Sequenceが返るまで再利用しません。

### 初期実装の同期方式

初期版では正しさを優先し、次を標準にします。

```text
DepthExecutionMode.SynchronousSameFrame
```

Native Render Event内で、

1. D3D11 BufferをCUDA Map
2. TensorRT推論
3. CUDA Stream完了待機
4. CUDA Unmap
5. Render Eventから戻る
6. 後続のUnity ComputeShaderがOutput Bufferを読む

という順序を保証します。

将来的に次を追加します。

```text
DepthExecutionMode.PipelinedOneFrame
```

こちらはOutput Bufferを2～3個用意し、1フレーム前の完了済み結果を使うことでRender Thread待機を減らします。ただし、映像との対応関係を崩さないよう、必ず`FrameId`を出力へ持たせます。

---

## 12. 遅延を増やさないスケジューリング

ライブ用途では、処理できなかった推論要求をFIFOへ溜めるべきではありません。

標準を`LatestFrameWins`にします。

```text
フレーム100 推論中
フレーム101 到着 → 保留
フレーム102 到着 → 101を破棄して102で更新
```

公開するモードは次の3つです。

```csharp
public enum DepthScheduleMode
{
    EveryFrame,
    FixedRate,
    LatestFrameWins,
    OnDemand
}
```

59.94 Hzで推論が間に合わない環境では、

* 映像出力：59.94 Hz
* 深度推論：29.97 Hz
* 深度Texture：時間フィルターで59.94 Hz利用

という運用ができます。

Runtime Statsには次を含めます。

```csharp
public readonly struct DepthRuntimeStats
{
    public readonly double PreprocessGpuMs;
    public readonly double InferenceGpuMs;
    public readonly double PostprocessGpuMs;
    public readonly double FrameAgeMs;

    public readonly ulong SubmittedFrames;
    public readonly ulong CompletedFrames;
    public readonly ulong DroppedFrames;

    public readonly long NativeMemoryBytes;
    public readonly long DeviceMemoryBytes;
}
```

---

## 13. サンプル構成

### Quick Start

依存のない標準サンプルです。

```text
Input
├── WebCamTexture
└── 同梱テスト画像へのフォールバック

Output
├── Original
├── Raw Depth
├── Stabilized Depth
├── Estimated Normal
└── Relit Result
```

マウスまたはUIスライダーで仮想ライトを動かします。

### Public API

* `Texture`を直接渡す
* `CommandBuffer`へ推論を挿入する
* Frame ID／Timestampを設定する
* 出力Textureを独自Materialで利用する
* 30 Hz推論と59.94 Hz描画を分ける

例を含めます。

### URP Relighting

* Renderer Feature
* Video／DeckLink入力を背景として合成
* キャラクターの発光位置を実写側のライトへ渡す
* 深度と法線をDebug View表示
* Render Pass Eventを変更可能

セットアップ画面は最初にQuick Startだけを自動インポートします。URPサンプルはURPが検出された場合だけ追加インポートします。

---

## 14. Project Settings

`Project Settings > Depth Relighting`を追加します。Unityの`SettingsProvider`でProject Settingsページを実装できます。([Unity Documentation][8])

```text
General
  Artifact Channel: Stable
  Default Model
  Default Precision
  Default Schedule Mode
  Artifact Root Override

Runtime
  Backend Version
  Native ABI
  TensorRT Version
  Current GPU
  Current Engine Compatibility

Rendering
  Default Depth Format
  Temporal Filter
  Normal Strength
  Source Color Encoding

Maintenance
  [ Verify Installation ]
  [ Rebuild Engine ]
  [ Clear Engine Cache ]
  [ Install Additional Model ]
  [ Export Offline Bundle ]
  [ Copy Diagnostic Report ]
```

プロジェクト共通設定は`ProjectSettings`、ライセンス同意やユーザー固有キャッシュパスは`UserSettings`に分けます。

---

## 15. Player Buildへの組み込み

ビルド時には次を検査します。

* 対象がWindows x64か
* D3D11が有効か
* Artifact Lockが存在するか
* Engineが現在のビルド環境で有効か
* BackendとEngineのABIが一致しているか
* 必須DLLが揃っているか

モデルやEngineを`Assets/StreamingAssets`へコピーしてプロジェクトを汚すのではなく、`BuildPlayerContext.AddAdditionalPathToStreamingAssets`で外部ディレクトリをビルドへ追加します。このAPIは2022.3でも、プロジェクトのStreamingAssetsフォルダへ事前配置せず、ファイルやディレクトリをPlayerへ含められます。([Unity Documentation][9])

Player内は次の構成にします。

```text
Application_Data/
├── Plugins/
│   └── x86_64/
│       └── DepthRelightUnity.dll
│
└── StreamingAssets/
    └── DepthRelight/
        ├── artifact-lock.json
        ├── runtime/
        │   ├── DepthRelightTensorRT.dll
        │   └── TensorRT runtime DLLs
        ├── engines/
        │   ├── engine.plan
        │   └── engine.meta.json
        └── licenses/
            └── Third Party Notices.md
```

通常Playerではネットワークダウンロードを行いません。ライブ本番PCで通信環境に左右されないよう、ビルド時点で必要物を固定します。

別PCへ配布する場合には、次の2モードを用意します。

### Local Machine Build

Editorを実行しているPCと、本番実行PCが同一の場合。

```text
SetupでEngine生成
→ PlayerへEngineを同梱
→ そのまま起動
```

### Target Provisioning

Editor PCと本番PCが異なる場合。

```text
Player＋ONNX＋Provisionerを本番PCへ配置
→ Provisionerを本番PC上で実行
→ 本番GPU向けEngineを生成
→ Player起動
```

Playerの初回起動時に黙ってEngineを生成するのではなく、明示的なProvisioning工程にします。

---

## 16. エラー設計

公開エラーコードを固定します。

```csharp
public enum DepthErrorCode
{
    None,

    UnsupportedPlatform,
    UnsupportedGraphicsApi,
    NoSupportedGpu,
    DriverUnavailable,

    ArtifactManifestInvalid,
    ArtifactDownloadFailed,
    ArtifactHashMismatch,
    ArtifactLicenseNotAccepted,

    NativePluginLoadFailed,
    BackendLoadFailed,
    NativeAbiMismatch,

    ModelNotFound,
    ModelProfileInvalid,

    EngineNotFound,
    EngineIncompatible,
    EngineBuildFailed,
    EngineDeserializeFailed,

    BufferRegistrationFailed,
    TextureFormatUnsupported,
    DeviceLost,

    InferenceFailed,
    Disposed
}
```

各エラーには、

* 人間向けメッセージ
* 詳細ログ
* 推奨アクション
* 再試行可能か
* Setup画面を開くべきか

を付けます。

例えばEngine非互換なら、例外だけを出すのではなく、

```text
The cached TensorRT engine was created for a different GPU.

Current GPU:
  NVIDIA GeForce RTX 4070

Engine GPU:
  NVIDIA GeForce RTX 3080

Action:
  Rebuild Engine
```

という表示にします。

---

## 17. セキュリティと運用

初期版から次を入れます。

* モデル・DLL・BuilderのSHA-256検証
* Artifact Manifest署名
* DLLロード先を固定
* ZIP Slip対策
* 一時ファイルからのAtomic Replace
* ダウンロード中断後の再開または安全な再取得
* Runtimeでは自動更新しない
* Telemetryは標準OFF
* 診断ログに映像データを含めない
* Artifact Lockによるバージョン固定
* CI用のオフラインインストール
* Setup CLI
* Native DLLのABIチェック
* Player Build時のArtifact完全性チェック

CI向けには次を用意します。

```text
Unity.exe
  -batchmode
  -quit
  -executeMethod Company.DepthRelighting.Editor.SetupCli.InstallRecommended
  -depthRelightOfflineBundle <path>
```

GPUがないCIではArtifact検証まで、GPU RunnerではEngine BuildとRuntime Self Testまで実行します。

---

## 18. ライセンス上の注意点

DepthARTのHugging FaceモデルページはApache-2.0と表示されていますが、モデルカード本文は空です。一方、2026年8月18日時点で確認できるGitHubリポジトリのルート一覧にはLICENSEファイルが見当たらず、README内にもライセンス記載を確認できませんでした。([Hugging Face][10])

そのため、配布方針は次のように分けます。

### モデル

* 公式Hugging Faceからセットアップ時に取得
* Apache-2.0表示とハッシュをセットアップ画面に表示
* 自社CDNへミラーする場合は再配布条件を改めて確認
* Third Party Noticesへ記載

### DepthART公式CUDA／TensorRTコード

* 明示的なライセンス確認前は、そのままコピーしてUPMへ含めない
* 作者から許諾を取る
* または明示的なライセンスを持つ実装を基に独立実装する
* Golden Testだけ公式出力と比較する

### TensorRT

NVIDIAのTensorRTライセンスは、条件を満たしたアプリケーションへのRuntime `.dll`／`.so`配布を認めています。ただし、Builderや付随ファイルを含む公開配布範囲については、実際に選定したTensorRTバージョンと配布物を固定した上で法務確認が必要です。([NVIDIA Docs][11])

ここは実装前の**Gate 0**にすべきです。

---

## 19. 実装順序

### Gate 0：権利と配布方式

* DepthARTモデル利用条件を確定
* Selective Scan実装の権利を確定
* TensorRT Runtime／Builderの配布方法を確定
* Artifact配布元と署名方式を確定

### Phase 1：Native CLI

* ONNXロード
* Selective Scan V3実装
* TensorRT Engine生成
* 画像1枚の推論
* 公式出力との比較
* FP16精度検証
* GPU Timing取得

### Phase 2：Unity D3D11 Interop

* Unity Native Plugin初期化
* `GraphicsBuffer`のCUDA登録
* ComputeShaderによる入力変換
* TensorRTへのBuffer直結
* 出力BufferのUnity利用
* Domain Reload／Device Reset対応

### Phase 3：公開API

* `DepthRuntime`
* `DepthSession`
* `ITextureFrameSource`
* Component API
* Frame ID／Timestamp
* Runtime Stats
* Error API

### Phase 4：UPMとセットアップ

* UPMレイアウト
* 自動セットアップ画面
* Artifact Downloader
* Hash／Signature
* Builder Process
* Self Test
* Project Settings
* Offline Setup CLI

### Phase 5：サンプルとビルド

* Quick Start
* Public API Sample
* URP Sample
* Build Processor
* Target Provisioner
* ドキュメント

### Phase 6：ライブ運用最適化

* Pipelined One Frame
* 29.97／59.94スケジューリング
* 深度時間安定化
* Depth境界補正
* DeckLink Adapter
* GPU Profiler Overlay
* D3D12対応

---

## 20. 完成条件

初期版のDefinition of Doneは次です。

* 新規UnityプロジェクトへUPM追加できる
* コンパイル後、セットアップ画面が一度だけ開く
* `Install Recommended`だけでモデルとRuntimeを取得できる
* 取得物すべてのハッシュが検証される
* 現在のGPU向けEngineが生成される
* Runtime Self Testが通る
* Quick Startが自動インポートされる
* サンプルシーンがエラーなくPlayできる
* 任意のUnity `Texture`を公開APIへ渡せる
* CPUへの画像Readbackを行わない
* フレームごとのManaged GC Allocationがない
* 推論が遅れた場合に古いフレームが蓄積しない
* Frame IDとTimestampで入力・出力対応を確認できる
* Playerがネットワークなしで動作する
* 別GPUのEngineを誤ってロードしない
* Setup、Editor、Playerの各エラーに復旧操作が表示される

この構成なら、最初はWebカメラで簡単に検証しつつ、実運用ではAVPro DeckLinkが出力するTextureを`DepthSession.Enqueue`へ渡し、FreeDや映像フレームのTimestampと合わせて扱える設計になります。

[1]: https://docs.unity3d.com/6000.2/Documentation/Manual/cus-samples.html "https://docs.unity3d.com/6000.2/Documentation/Manual/cus-samples.html"
[2]: https://github.com/xuefeng-cvr/DepthART "https://github.com/xuefeng-cvr/DepthART"
[3]: https://docs.nvidia.com/cuda/cuda-c-programming-guide/ "https://docs.nvidia.com/cuda/cuda-c-programming-guide/"
[4]: https://docs.unity3d.com/ja/current/Manual/native-plugin-interface.html "https://docs.unity3d.com/ja/current/Manual/native-plugin-interface.html"
[5]: https://docs.unity3d.com/6000.5/Documentation/Manual/class-AssemblyDefinitionImporter.html "https://docs.unity3d.com/6000.5/Documentation/Manual/class-AssemblyDefinitionImporter.html"
[6]: https://github.com/xuefeng-cvr/DepthART/blob/main/deploy/shared/selective_scan/trt_plugin/selective_scan_plugin.cpp "https://github.com/xuefeng-cvr/DepthART/blob/main/deploy/shared/selective_scan/trt_plugin/selective_scan_plugin.cpp"
[7]: https://docs.unity3d.com/6000.5/Documentation/Manual/upm-api.html "https://docs.unity3d.com/6000.5/Documentation/Manual/upm-api.html"
[8]: https://docs.unity3d.com/6000.5/Documentation/ScriptReference/SettingsProvider.html "https://docs.unity3d.com/6000.5/Documentation/ScriptReference/SettingsProvider.html"
[9]: https://docs.unity3d.com/ja/2022.3/ScriptReference/Build.BuildPlayerContext.AddAdditionalPathToStreamingAssets.html "https://docs.unity3d.com/ja/2022.3/ScriptReference/Build.BuildPlayerContext.AddAdditionalPathToStreamingAssets.html"
[10]: https://huggingface.co/Fengxue93/DepthART "https://huggingface.co/Fengxue93/DepthART"
[11]: https://docs.nvidia.com/deeplearning/tensorrt/latest/reference/sla.html "https://docs.nvidia.com/deeplearning/tensorrt/latest/reference/sla.html"
