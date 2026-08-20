# MizoTake Realtime Depth

Unity上でWebCamまたは動画の単眼相対DepthをGPU推論し、実写へのライト注入と実写Depthによる仮想ライト遮蔽を行うUnity Package Manager（UPM）パッケージです。

現在の主経路は、同梱したDepth Anything V2 Smallの448×252 ONNXモデルをUnity AI Inference 2.6.1の`GPUCompute`で実行します。[当初設計案](spec/spec.md)にあるDepthART、TensorRT、CUDA/D3D11 Interop、DeckLink連携は将来構想であり、現時点の実装には含まれません。

## 現在の状態

| 項目 | 状態 |
| --- | --- |
| WebCam入力 | 実装済み。向き補正後の全解像度表示と推論用低解像度Textureを分離 |
| 動画入力 | `VideoTextureFrameSourceBehaviour`を実装済み。任意のclip／URLを別途用意して決定論的な録画検証が可能 |
| AI Depth | Depth Anything V2 Small、448×252、相対Depth、Unity AI Inference GPUCompute |
| RGB／Depth同期 | 同一`FrameId`のカラーSnapshotとDepthを合成 |
| 実写リライティング | 相対Depthから表面を近似し、screen-space visibilityを使ってライトを注入 |
| 仮想ライト遮蔽 | 実写Depthと仮想球Depthを画素単位で比較し、手などによる部分遮蔽に対応 |
| Depth安定化 | RGB-guided spatial filter、sample-count-capped temporal mean、孤立した遠方欠けの1フレーム保持 |
| Native／TensorRT | 未実装 |
| Metric Depth／カメラ校正 | 未実装 |
| DeckLink | 未実装 |

manifestのバージョンは`0.1.0`ですが、この開発スナップショットには[CHANGELOGのUnreleased変更](Packages/com.mizotake.realtime-depth/CHANGELOG.md)が含まれます。まだ対応するGit tagやGitHub Releaseは作成していないため、下記のUPM URLはバージョン固定ではなくGitHubのデフォルトbranchを参照します。

## 必要環境

- Unity 6000.0（開発・検証環境: 6000.0.79f1）
- `com.unity.ai.inference` 2.6.1（パッケージ依存として自動解決）
- WebCamサンプルではWebCamとComputeShader対応GPU
- サンプルシーンではUniversal Render Pipelineを使用。検証projectはURP 17.0.4
- 検証済み構成: Windows 11、Direct3D 11、NVIDIA GeForce RTX 4070

UPM本体のmanifestはURPへ直接依存していません。サンプルを別projectへImportする場合は、URPを別途導入してURP Assetを設定してください。macOS、Linux、AMD／Intel GPU、Direct3D 12での動作は未検証です。パッケージコードがこれらを明示的に拒否するという意味ではありません。

## セットアップ

### 取得済みのsourceを開く

1. Git LFSでONNXが取得済みであることを確認します。
2. Unity HubからsourceのルートをUnity 6000.0で開きます。
3. Package Managerで`MizoTake Realtime Depth`を選択します。
4. `Samples`から`WebCam Relighting`または`CG and Live Action Relighting`をImportします。
5. Importされたsample sceneを開いてPlay Modeへ入ります。

このリポジトリには開発確認用としてImport済みサンプルも`Assets/Samples/`に含まれます。配布元としての正本は`Packages/com.mizotake.realtime-depth/Samples~/`です。

### ローカルUPMパッケージとして追加する

別のUnityプロジェクトからPackage Managerの`Add package from disk...`を選び、次を指定します。

```text
<clone先>/Packages/com.mizotake.realtime-depth/package.json
```

### Git URLからUPMパッケージとして追加する

ONNXモデルはGit LFSで管理しているため、Unityを起動する前にGitとGit LFSをインストールし、`git lfs install`を1回実行してください。

1. Unityで`Window > Package Management > Package Manager`を開きます。
2. `+`メニューから`Install package from git URL...`を選びます。
3. 次のURLを貼り付けて`Install`を選びます。

```text
https://github.com/MizoTake/UnityRealtimeDepth.git?path=/Packages/com.mizotake.realtime-depth
```

`Packages/manifest.json`を直接編集する場合は、`dependencies`に次を追加します。

```json
"com.mizotake.realtime-depth": "https://github.com/MizoTake/UnityRealtimeDepth.git?path=/Packages/com.mizotake.realtime-depth"
```

このURLでインストールするには、対象branchとGit LFS objectがGitHubへpush済みである必要があります。再現可能な配布には、バージョン確定後に`?path=/Packages/com.mizotake.realtime-depth#<tag-or-commit>`のように実在するtagまたはcommitを固定してください。パッケージのImport後はPackage Managerの`Samples`から必要なサンプルをImportできます。サンプルには別途URPの導入とURP Assetの設定が必要です。

## サンプル

### WebCam Relighting

`WebCam Relighting`は現在の推奨サンプルです。

1. `Assets/Samples/MizoTake Realtime Depth/0.1.0/WebCam Relighting/Scenes/WebCamRelighting.unity`を開きます。
2. WebCamを接続してPlay Modeへ入ります。
3. 手を白／オレンジ色の球より手前・奥へ動かし、遮蔽の変化を確認します。
4. `Light depth`で仮想球を人物と背景の間へ調整します。
5. `Debug`でRelative Depth、light visibility、sphere occlusionを切り替えます。

- WebCam映像を常時フル解像度の表示Textureへ更新
- 推論入力だけを最大448×252相当へ縮小
- 4:3や縦長映像は448×252へ引き伸ばさずletterbox変換
- カラーSnapshot、Depth、仮想ライト状態を同一FrameIdで合成
- 白い発光球と色付きhaloを表示
- 手などがライトより手前に来た部分だけ球を遮蔽
- Relative Depth、visibility、sphere occlusionのDebug Viewを表示

既定のWebCam要求は640×480／30 fpsです。Unityの`WebCamTexture`では実際のmedia typeを固定できないため、カメラやドライバーによって解像度・フレームレートが変わります。

### CG and Live Action Relighting

1つのUnity `Point Light`がURPのCGプリミティブと実写plateの両方へ影響する構成を確認できます。WebCamが利用できない場合は同梱plateを使います。

このサンプルはAIモデルではなく、`ApproximatePreview` backendを使う旧APIの統合確認用です。AI Depthの確認には`WebCam Relighting`を使用してください。

## 処理パイプライン

```text
WebCamTexture / VideoPlayer
    -> orientation-corrected full-resolution color RT
    -> bounded processing RT
    -> GPU aspect-fit 448x252 model input
    -> Depth Anything V2 Small / Unity AI Inference GPUCompute
    -> per-frame relative-depth normalization
    -> RGB-guided spatial refinement
    -> sample-count-capped temporal accumulation
    -> screen-space light visibility
    -> real-depth vs virtual-light-depth comparison
    -> synchronized full-resolution composite
```

Runtimeの主経路では`ReadPixels`、`GetPixels`、`AsyncGPUReadback`を使用しません。GPU ReadbackはComputeShaderの出力を検証するテストだけで使用します。

## Depth蓄積と欠け抑制

安定した画素では、最初の4 accepted samplesを算術平均します。sample countが4へ達した後は、新しい値を1/4ずつ反映する再帰平均になるため、厳密な「直近4フレームだけ」のsliding-window averageではありません。

既定値は次のとおりです。

| 設定 | 既定値 | 意味 |
| --- | ---: | --- |
| `TemporalAccumulationFrames` | 4 | 安定領域のsample-count上限 |
| `TemporalOutlierHoldFrames` | 1 | 周囲が履歴と一致する孤立した遠方欠けの最大保持数 |
| `TemporalHistoryResetGapSeconds` | 0.2 | capture stall後に古い履歴を破棄する時間 |

色またはDepthが変化した画素は履歴を弱めるか破棄します。Depth値が大きいほど近い規約なので、新しい近景は保持せず即時反映します。孤立した遠方方向の外れ値だけを最大1 accepted source frame保持し、人物全体の移動を過去Depthへ固定しないようにしています。

## 検証結果

2026-08-20時点のローカル検証結果です。

| Gate | 結果 |
| --- | --- |
| Unity Compile | 0 errors / 0 warnings |
| EditMode | 43 passed / 0 failed |
| PlayMode | 6 passed / 0 failed（隔離したUnity batch project） |
| Windows Player script／assembly compile | 37 assemblies、0 errors / 0 warnings |
| UPM audit | 0 errors / 0 warnings |
| Console | Warning / Error 0 |

RTX 4070上のUnity Editorで640×480／30 fpsの決定論的なH.264動画を入力し、300 Editor framesを計測しました。

| 指標 | 蓄積処理前 | 蓄積処理後 |
| --- | ---: | ---: |
| Frame Time Median | 16.72 ms | 16.51 ms |
| Frame Time P95 | 20.54 ms | 20.57 ms |

Editor UI、Profiler、Screenshot取得の影響を含むため、GPU kernel単体やPlayer性能の保証値ではありません。差は計測ノイズの範囲であり、高速化の証明ではなく大きなframe-time回帰が見られなかったことを示す参考値です。ローカルのLogitech C922は640×480要求時にも約15.1–15.6 fpsで、WebCam captureそのものが律速しました。

PlayModeは隔離したbatch projectでのAPI／Shaderテストであり、通常のEditor PlayMode操作や実WebCamの画質受入を置き換えるものではありません。Playerはscript／assembly compileまでで、Player buildの起動確認は未実施です。

## 既知の制約

- 出力はaffine-invariantな相対Depthで、メートル距離ではありません。
- モデル出力をフレームごとにmin/max正規化するため、シーン全体のDepth scaleが揺れる場合があります。
- 仮想ライトは同じnormalized relative-depth空間に配置しています。Unity cameraのworld-space depthと直接比較できません。
- リライティングと影は画面内Depthを使うscreen-space近似です。画面外や隠れた形状は扱えません。
- 蓄積処理は単発の孤立欠けと静止領域の揺れを抑えますが、継続的な誤推定を復元するものではありません。
- `WebCamTexture`はWindowsのcamera media typeやMJPEG／YUY2を選択できません。厳密なcapture制御にはMedia Foundationなどのnative backendが必要です。
- 任意のworld-space CGを実写Depthで遮蔽するには、metric depth、camera intrinsics、projection alignment、または校正済み変換が必要です。

## ライセンス

- パッケージコード: MIT License
- 同梱した改変ONNX: Depth Anything V2 Small派生物、Apache License 2.0
- Unity AI Inference: Unity package terms
- 非WebCamサンプルplate: このサンプル用に生成した画像

ONNXの出典、変更内容、profile、SHA-256、同梱Apache-2.0本文は[Third Party Notices](Packages/com.mizotake.realtime-depth/Third%20Party%20Notices.md)を参照してください。ONNXファイルは約99.1 MBのためGit LFSで管理します。

## リポジトリ構成

```text
Packages/com.mizotake.realtime-depth/  UPMパッケージ本体
  Runtime/                             Runtime API、Component、Shader、ONNX
  Editor/                              Setup診断とProject Settings UI
  Tests/                               EditMode／PlayModeテスト
  Samples~/                            配布用サンプル
  Documentation~/                      Package Manager向けドキュメント
Assets/Samples/                        開発確認用にImportしたサンプル
spec/spec.md                           Native／TensorRTを含む当初設計案
```

詳細は[パッケージREADME](Packages/com.mizotake.realtime-depth/README.md)と[Package Documentation](Packages/com.mizotake.realtime-depth/Documentation~/index.md)を参照してください。
