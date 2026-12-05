# Test audit, 2026-12-04

Read-only audit by four agents, one per area. Findings are from reading the code unless marked.

All fixed (2026-12-05); the commits say why each was fixed the way it was. Left on purpose:
- MouseMiddleClickTests reads WPF's internal handler list: a simulated click can't tell one handler from two, and two is the v0.79 double-close bug.
- SelectionManagerTests' Draw tests still build RenderEngineComponent by hand; Draw needs GPU render items. The logic is tested through PickSampleIndices / ClampSampleIndices.
- VanillaAnimations keeps one static runner for the whole run, deliberately.
- "Gltf tests rebuild the Karl pack per test" turned out not to matter: sharing it saved nothing measurable (most time is in two import tests).
- SystemFolderContainer's `_suppressWatcher` has no test that fails without it, because it is redundant: the 300 ms debounce and the on-disk comparison already ignore AE's own writes. Production code left as is.
- TimelineControlTests still forces a GC and checks a WeakReference: that is how a leak test works. The audit's "Keyboard.Focus" was wrong; the file never called it.
- FolderPluginTests still loads the plugin into the default AssemblyLoadContext, because the app does and the test checks that the plugin binds to the host's Shared.Core. The DLL stays locked, so each run deletes the folders earlier runs left.
- MusicEndToEndRun leaves `%TEMP%\ArabyMusicRun`: it is [Explicit], and the pack it writes there is what a person runs it for.
- RmvMeshBuilderSceneTests' `...QuantizesTo255` still requires exactly 255: pinning the quantiser is that test's job. It rounds now, and the other two bone-weight checks allow for rounding.
- LanguageFilesTests.Owners never built a runner (the audit was wrong there). It loads the plugin assemblies, which it needs to list their language files.
- FindMusicDat's "dereference before the null assert" can't throw: it reads a value tuple, so `.Pack` is just null and the assert fires.

Second pass (2026-12-05, branch test-audit-leftovers): the Tools-menu TestCaseSources list editors without booting a runner, the last type-compare in MetaDataEditorMultiSelectTests compares instances, every test PackFileService fails on a message box, SkeletonAnimationLookUpHelperTests holds a real load instead of using reflection, a PackFileContainer save has a passing test, SimpleSystemFolderContainerFactory is renamed FolderSnapshotContainerFactory (it is a snapshot on purpose), and CI uses setup-dotnet@v4.

Found while fixing, and fixed: `MemorySource.PeekData(size)` threw for data shorter than `size`. SkeletonAnimationLookUpHelper peeks 100 bytes of every in-memory .anim, and nothing caught the throw, so one short in-memory .anim stopped the initial skeleton index at its pack, and every lookup that waited for that index rethrew the exception. PeekData now gives at most the file's own bytes in every source, and the initial load logs and skips a pack it can't index.

Status:
- Shared.CoreTest, ByteParsingTest, Shared.UiTest, Testing\Shared, CI: done (below)
- GameWorld.CoreTest, E2EVerification: done (below)
- Audio, Csc, Gltf, TextureImportExport, Ipc: done (below)
- Other editor test projects: done (below)

## Top fixes by payoff

1. **AssetEditorTestRunner.MockServices doesn't remove anything.** `services.Remove(new ServiceDescriptor(...))` compares references, so it always returns false (confirmed by running it). The real WpfGame, KeyboardComponent, MouseComponent, WindowKeyboard, SystemFolderContainerFactory and StandardDialogs registrations stay in the container. The mocks only win because the last registration wins. Copy-paste bug at lines 176-177: `services.Remove(mouseDescriptor)` where `windowsd` was meant. The ISystemFolderContainerFactory mock is also registered Scoped where the real one is Singleton. Fix: use `RemoveAll<T>()` / `Replace(...)`.
2. **AssetEditorTestRunner isn't IDisposable**, so no test disposes its service provider. Also, TestCaseSource methods build whole runners during test discovery (EditorGameComponentsTests:25, ToolsMenuEditorsTests:31, LanguageFilesTests.Owners).
3. **WpfGameMock.cs:26 hard-codes the `bin\Debug` content path.** CI runs Release and only works because an earlier Debug build step created that folder. ResourceLibraryContentTests.cs:20 has the same problem.
4. **A real MessageBox can hang testhost.** Many tests create `new PackFileService(...)` without a mock MessageBoxProvider:
   - PackFileServiceTest
   - PackFileService_AddFilesToPack
   - PackFileService_DeleteFolder
   - FileCompressionTests
   - FileEncryptionTests
   - PackFileTreeTestBase
   - PackFileSerivceTestHelper

   Fix: a test default provider, in one shared factory, that throws or records calls.
5. **Real bug in a test helper, IRmvMaterialExtentions.cs:29-30.** UvScaleX is set twice and UvScaleY is never set. Nothing asserts UV scale, so the bug is hidden.
6. **SkeletonAnimationLookUpHelper tests.**
   - KarlPackTests reads private fields by reflection, while the background load is still writing to them, and polls with Thread.Sleep.
   - SkeletonAnimationLookUpHelperTests has a Stopwatch < 200 ms assert, and its Set()/Dispose() calls are not in a finally block.
   - Fix: add a load-completed hook.

## Shared / UI / utility / CI

- **PackFileBrowserViewModelTests.CreatePackfiles (336-347) adds the same container twice.** It calls `CreateNewPackFileContainer`, which already adds it, then `AddContainer` again; the same happens at lines 426, 439 and 527. PackFileService has no duplicate guard when SystemFilePath is null.
- **Fixture-wide mocks leak setups between tests:**
  - FileSaveServiceTests:20-21
  - SystemFolderContainerTests_ExcludedPaths:17, a watcher mock shared by every test
- **SystemFolderContainer_PackFileBrowserIntegrationTests.SeedFile (750-769) leaks containers.** UnloadPackContainer doesn't dispose them, and the old containers stay subscribed to the shared watcher mock.
- **Real watcher with polling:** SystemFolderContainerTests_RealWatcher:70-73.
- **Real clipboard:** CopyNodePathCommandTests:49. EditWatcherTests and TimelineControlTests need an interactive desktop (Keyboard.Focus); TimelineControlTests also relies on GC through a WeakReference.
- **Tests that can't fail, or don't test their name:**
  - PackFileServiceUtilityTests:15-20 sorts the result itself before asserting
  - EventHubTests Unsubscribe (186-210) publishes an event nobody subscribed to
  - FileEncryptionTests never checks that the bytes changed
  - SaveAsPackFileContainerCommandTests:55 ends in Assert.Pass and verifies nothing
  - SaveAsPackFileContainerCommandTests:79-81 only checks the wait cursor
  - SavePackFileContainerCommandTests:42-60 and 80-95 assert a path the test set itself
  - DoubleClickCommandTests:106-131 uses 3 files against a limit of 200
  - PackFileContainerLoaderTests:57 is named "ShowsError" but asserts no dialog
  - SystemFolderContainerTests_Integration:854 (B15) never tests move or delete
- **UInt64 parser has no tests.** UInt64ParserTest.cs actually tests UIntParser. Parser tests mostly round-trip through the same parser, so an endianness bug would pass.
- **Reflection into private code:**
  - SavePackFileWindowTests:41
  - MouseMiddleClickTests:37-41
  - `_suppressWatcher` in SystemFolderContainerTests_Write and _Watcher
- **Helpers that hide failures:**
  - PathHelper.GetDataFile returns "" where GetDataFolder throws
  - SimpleSystemFolderContainerFactory builds a PackFileContainer, not a SystemFolderContainer
  - InMemoryPackFileContainerCacheHelper swallows exceptions
  - RmvHelper "vertex count" actually sums IndexList.Length
  - RmvHelper:75 has an unchecked `as` cast
- **Ignored or vague assertions:**
  - Assert.Ignore in 4 of 6 cases of PackFileContainerTests_SaveToDisk
  - a magic `5` in Integration:674
  - `>= 10` against 11 folders listed in a comment in GetAllFilesByFolder:18
- **CI:** all 23 test projects are in the solution and CI runs them all. The workflow uses actions/checkout@v2.

## GameWorld.CoreTest / E2EVerification

- **ParticleRenderItemTests leaves state on a GPU device shared by the whole fixture.**
  - The AmbientCube effect parameter is not reset in a finally block (lines 151/154 and 225/228).
  - Sampler states are left set (lines 449, 1024 and 1046).
  - Textures are never disposed (around lines 320 and 1106).
- **SelectionManagerTests:**
  - The file itself says "This test is terrible!".
  - It builds RenderEngineComponent with all-null dependencies and sets private fields by reflection.
  - It only asserts DoesNotThrow.
  - Its "IndicesAreClamped" test never checks any clamping.
- **IntersectionMathTests:92 and :105.** The reflection `?.SetValue` does nothing if the property is missing, and the ray misses the triangle anyway, so these tests pass whether or not the early-out works.
- **FolderPluginTests:**
  - It leaks folders into %TEMP% on every run; the loaded DLL keeps them locked.
  - It loads the plugin into the default AssemblyLoadContext.
  - Its finally catches IOException but not UnauthorizedAccessException.
  - It never disposes the DependencyInjectionConfig.
- **GltfExport_Tests.cs** is entirely commented-out tests with hard-coded Steam and C:/franz paths.
- **ParticleSimulatorTests:43-45** uses Task.Run + Wait(20 s); a hung simulator keeps spinning on a thread-pool thread.
- **VfxResolverTests:48-51** writes a temp file only to get a data source that fails to read. Use a throwing stub instead.
- **RigidModelFormatTests** reads every model in full during test discovery, and has zero cases if nothing matches.
- **DeleteObjectsCommandTests.cs** is an empty class.
- **[Explicit] tool "tests" that assert nothing** should move to a tool category:
  - VfxFrameCost
  - VfxPreviewRender
  - VanillaVfxSurvey
  - AnimationV8PluginCrossCheck
- **Real-filesystem tests that are fine as they are:** the production code takes no IFileSystemAccess, and the tests clean up.
  - DirectPackEditingTests
  - PackChangedOnDiskCheckerTests
  - ApplicationFolderCleanerTests
  - ImportPackAsProjectTests
  - PluginDiscoveryTests

## Audio / Csc / Gltf / Texture / Ipc

- **VanillaBankReader.cs:19** reads WH3_GAME_DIRECTORY, not the repo-standard WH3_DATA, and falls back to a hard-coded `D:\SteamLibrary\...` folder. On this PC every Audio game-data test therefore runs against the live install, unasked, so results change when the game patches. CreateProvider also gets three different kinds of folder from its callers.
- **MusicEndToEndRun.cs:38 and MusicTreeEndToEndRun.cs:31** hard-code a .wav on the Desktop.
  - MusicEndToEndRun leaves %TEMP%\ArabyMusicRun behind.
  - FindMusicDat dereferences a value before its null assert.
- **MusicDatTests_Explore.cs:**
  - WriteDumps (472-486) is a non-Explicit test that asserts nothing and writes to %TEMP% on every run.
  - ParsesWholeFile (:21) has no assert.
  - DeclaredResultSlots (:314-317) can return early and pass without checking anything.
- **AudioCacheTests:395-425:** ConcurrentCallersShareOneBuild never checks that there was only one build.
- **CscSaveFailureTests** builds the view model with GetUninitializedObject and sets private fields by name. CscGizmoDragTests:26/32 passes six `null!` dependencies and invokes OnDragStart/OnDragEnd by string reflection.
- **Names the asserts don't back up:**
  - AnimationRoundTripTests:184 and :245 never check scale
  - EmbeddedTextureImportTests:28
  - CscBrokenAttachTreeTests:43
  - ComputeSubSceneTimeTests:65-75: the duration parameter does nothing
- **Leftover scaffolds named `Test()`:**
  - RmvToGltfExporterTests:111-155: empty validate sections, a commented-out assert, a `C:\test` path
  - GltfIToRmvImporterTests:52: result ignored, six unused locals, magic counts
- **RmvMeshBuilderSceneTests:322, :364 and :751** ignore the import result, so a failed import shows up as a confusing error.
- **GltfToRmvImporterViewModelTests:132-136** gives a hang test only a 1 s wall-clock limit, and a regressed hang spins forever.
- **RealAssetGltfExportTests:41 and :147:** [CancelAfter] does nothing, because the tests take no CancellationToken.
- **Bone-weight checks require exactly 255:** GltfFullWorkflowImportTests:143-146 and RmvMeshBuilderSceneTests:132 and :506. They sum truncated bytes, so any quantiser change breaks them.
- **Slow fixtures rebuilt for every test:** VanillaCscTests reloads six packs per test, and the Gltf tests rebuild the Karl pack service in nearly every test.
- **VanillaMusicRoundTripRun:80:** `TryAdd` keyed by HIRC id compares duplicate ids against the wrong bytes.
- **MusicDatMutationTests:**
  - 330-356 use asymmetric splice-boundary checks with no explanation
  - :245 passes if the list is empty
- **Test.Audio.csproj shares its folder with Editors.Audio.csproj.**
  - The production project needs a `<Compile Remove>` per test file.
  - A stray untracked `Editors.Audio_*_wpftmp.csproj` breaks `dotnet test Editors\Audio`.
  - The music tests should move next to MusicProjectEditor.
- **Minor:**
  - ESF/CSC format tests live in Test.CscEditor instead of GameWorld.CoreTest/GameFormats.
  - PackPathResolverTests:221 has actual and expected swapped.
  - DdsTextureExporterTests:296-314 uses a copy of the production formula as its only expected value.
  - Gltf helpers are copy-pasted across three files.
  - SkeletonAnimationLookUpHelper is not disposed.
  - Pinned magic counts in the music tests.
  - The MusicDatFixtures Lazy caches exceptions, so one failure poisons every later test.
  - IpcRequestReadingTests:272 ignores the result of `accept.Wait`.
  - Test.Ipc uses old package versions.

## Other editor test projects

- **MeshFitter_EndToEndTests.cs:27** starts with `return;`, so it always passes and nothing after it runs.
- **LoadAndSaveBase.AssertTexture (90-104)** never fails when `expected` is false. Every `AssertTexture(..., false)` call in LoadAndSave_RmvMaterials therefore checks nothing.
- **MenuBarKeyboardHandlingTests** only exercises the test double `TestableKeyboardHandler`, never the real menu bar. The MenuBarKeyboardDispatcherTests comment claims coverage of a bug that no test covers.
- **SkinWrapRiggingCommandTests:**
  - 160-181: LimitsTo2Bones passes even if Execute does nothing, because the target vertex starts at zero.
  - 44-54: sets private fields by reflection on a mock built with null constructor arguments.
- **CombatMetaDataEditSessionTests:184-185 and 195-196** assert CanUndo twice where one of each pair should be CanRedo.
- **MetaDataMarkerPickingTests:46-70** never passes the "removed" marker to Pick, so the assert about it is always true.
- **Tests that pass when the input set is empty or the edit did nothing:**
  - SkeletonEditor_UndoTests Move_Undoes (56-66) never checks that the move happened before undoing it
  - MetaDataTimelineTests:235-242 passes if there are no whole-animation markers
  - AnimationRemapperHumanoidPoseTests KeepsUnmappedBindChannels (84-109) asserts nothing if every bone is mapped
- **ReloadingEditorsOfChangedFilesTests** uses the real %TEMP%, so it has the same virus-scanner exposure the Skeleton test had. It tests the Text Editor, so it belongs in the shared editors' tests.
- **VfxEditorAppTests:**
  - 994-1002: Open() pumps the dispatcher with no timeout, so it can hang instead of failing.
  - 341-365: the screenshot test deletes its PNGs in `finally`, so a locked file fails the test.
- **HelloPluginManifestTests:47-52** expects exactly one DLL in the build output. A stale DLL left by an incremental build gives a false failure.
- **VanillaVfxTests:11 and :46** are [Explicit] as well as Assume-gated, so they never run. Their exact counts break on any game patch.
- **VfxAppRender** is a harness with no asserts, not a test.
- **Vanilla pack helpers:**
  - VanillaRiders reloads four packs on every call.
  - VanillaAnimations keeps a static runner forever.
  - Fix: one shared, thread-safe lazy cache.
- **Dead or misleading:**
  - KitbashEditor_SaveTests is entirely commented out.
  - LoadAndSave_Geometry:25-69 is a verbatim copy of LoadAndSave_WsModel:28-72.
  - AnimationRetargeTool_ComplexUseCase Step4 (113-119) asserts nothing.
  - SkeletonTool_ComplexUsecase:
    - DuplicateBone (124-128) is empty.
    - IntegrationTest_0 is a meaningless name.
    - Unexplained exact floats and the magic number 56.
  - GameSkeleton_DeleteBoneTests:8-15: the comment contradicts the data.
- **Reflection into private methods:**
  - CombatMetaDataGizmoTests:28-31
  - KeyframeEditorTests:220-225 (SelectFromPoint)
- **Minor:**
  - Copy-pasted setups in KeyframeEditorTests and MetaDataEditorMultiSelectTests.
  - MetaDataEditorMultiSelectTests compares tag types instead of instances.
  - Comments that contradict the code in MetaDataEditorViewModelTests.
  - CampaignAnimationBinRoundTripTests compares counts only.
  - [Apartment(STA)] is applied inconsistently.
  - Rider tests throw a NullReferenceException through the `log!` pattern.
  - HelloPluginTests pins SharedEditorsPlugin's exact editor list.
