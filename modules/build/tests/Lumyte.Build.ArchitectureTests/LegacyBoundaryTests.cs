using System.Xml.Linq;
using Xunit;

namespace Lumyte.Build.ArchitectureTests;

/// <summary>Preserves source and dependency regression checks formerly run by Python in CPU jobs.</summary>
public sealed class LegacyBoundaryTests
{
    /// <summary>Preserves production map drawing dependencies.</summary>
    [Fact]
    public void MapsUiProductionClosureIsGraphFree()
    {
        HashSet<string> names = Closure("src/Maps/Lumyte.Maps.UI/Lumyte.Maps.UI.csproj", false, true);
        Assert.Contains("Lumyte.Graphics.Drawing2D", names);
        Absent(names, "Lumyte.Graphics.Drawing2D.RenderGraph", "Lumyte.Graphics.RenderGraph", "Lumyte.Graphics.Pipelines", "Lumyte.Graphics.Hosting", "Lumyte.Pipelines", "Lumyte.Documentation.Runner", "Lumyte.Graphics.Wgpu", "Lumyte.Graphics.Vulkan");
    }
    /// <summary>Preserves the public map options contract.</summary>
    [Fact]
    public void MapOptionsDoNotExposePipelineImplementation()
    {
        string source = Read("src/Maps/Lumyte.Maps.UI/MapTileLayerOptions.cs");
        Absent(source, "DrawingPipelineBuilder2D", "RenderGraph");
        Assert.Contains("DrawingRetentionOptions2D", source);
    }
    /// <summary>Requires the dedicated xUnit job rather than duplicated CPU checks.</summary>
    [Fact]
    public void DependencyGuardRunsInDedicatedXunitJob()
    {
        Assert.Equal("Architecture", Xml("modules/build/tests/Lumyte.Build.ArchitectureTests/Lumyte.Build.ArchitectureTests.csproj").Descendants("LumyteTestCategory").Single().Value);
        string workflow = Read(".github/workflows/composition.yml");
        Assert.Contains("  architecture-linux-x64:", workflow);
        Assert.Contains("dotnet test modules/build/tests/Lumyte.Build.ArchitectureTests/", workflow);
        Absent(workflow, "test_virtual_scroll_boundaries.py", "test_ui_test_boundaries.py", "test_fake_input_boundaries.py");
    }
    /// <summary>Preserves managed map CPU dependencies.</summary>
    [Fact]
    public void MergedMapsCpuTestsAreGraphFree()
    {
        HashSet<string> names = Closure("tests/Maps/Lumyte.Maps.Tests/Lumyte.Maps.Tests.csproj");
        Absent(names, "Lumyte.Graphics.Drawing2D.RenderGraph", "Lumyte.Graphics.RenderGraph", "Lumyte.Graphics.Pipelines", "Lumyte.Pipelines", "Lumyte.Graphics.BenchmarkDevice", "Lumyte.Graphics.Hosting");
        Assert.Contains("Lumyte.Tests.Fake2D", names); Assert.Contains("Lumyte.Tests.Fake3D", names);
        Assert.False(File.Exists(FilePath("tests/Maps/Lumyte.Maps.Session.Tests/Lumyte.Maps.Session.Tests.csproj")));
    }
    /// <summary>Requires the fake three-dimensional device to depend only on contracts.</summary>
    [Fact]
    public void Fake3DReferencesOnlyAbstractions()
    {
        Assert.Equal(["../../src/Graphics/Lumyte.Graphics.Abstractions/Lumyte.Graphics.Abstractions.csproj"], References("tests/Lumyte.Tests.Fake3D/Lumyte.Tests.Fake3D.csproj"));
        Assert.DoesNotContain("InternalsVisibleTo Include=\"Lumyte.Maps.Tests\"", Read("src/Graphics/Lumyte.Graphics.Drawing2D/Lumyte.Graphics.Drawing2D.csproj"));
        Assert.True(File.Exists(FilePath("tests/Graphics/Lumyte.Graphics.Drawing2D.Tests/Cpu/ScanlineCoveragePlanTests.cs")));
    }
    /// <summary>Preserves host-free map UI CPU dependencies and separate host subjects.</summary>
    [Fact]
    public void MapsUiCpuDoesNotPullInApplicationHost()
    {
        Absent(Closure("tests/Maps/Lumyte.Maps.UI.Tests/Lumyte.Maps.UI.Tests.csproj"), "Lumyte.UI.Application.Headless", "Lumyte.UI.Application", "Lumyte.Graphics.Drawing2D.RenderGraph", "Lumyte.Graphics.RenderGraph", "Lumyte.Graphics.Pipelines", "Lumyte.Pipelines", "Lumyte.Graphics.Hosting");
        const string Folder = "tests/Maps/Lumyte.Maps.UI.Tests";
        Assert.False(File.Exists(FilePath(Folder + "/Shared/ApplicationRetirementTests.cs")));
        Assert.True(File.Exists(FilePath(Folder + "/Host/ApplicationRetirementTests.Fixtures.cs")));
        Assert.Equal("Cpu", Xml(Folder + "/Lumyte.Maps.UI.Host.Tests.csproj").Descendants("LumyteTestCategory").First().Value);
        Assert.Contains(References(Folder + "/Lumyte.Maps.UI.Host.Tests.csproj"), r => r.Contains("Lumyte.UI.Application.Headless.csproj", StringComparison.Ordinal));
    }
    /// <summary>Preserves independent fake drawing contract tests.</summary>
    [Fact]
    public void Fake2DSelfTestsAreIndependentOfSvg()
    {
        Assert.Equal(["../Lumyte.Tests.Fake2D/Lumyte.Tests.Fake2D.csproj"], References("tests/Lumyte.Tests.Fake2D.Tests/Lumyte.Tests.Fake2D.Tests.csproj"));
        Assert.False(File.Exists(FilePath("tests/Graphics/Lumyte.Graphics.Svg.Tests/Fake2DTests.cs")));
        string source = Read("tests/Lumyte.Tests.Fake2D.Tests/Fake2DTests.cs");
        Assert.Equal(5, Count(source, "[InlineData(")); Assert.Contains("ComplexClipsAreRejectedInsteadOfApproximated", source); Assert.DoesNotContain("SvgDocument2D", source);
        string svg = Read("tests/Graphics/Lumyte.Graphics.Svg.Tests/SvgDrawingTests.cs");
        Assert.Contains(".ObservedCommands()", svg); Assert.DoesNotContain(".Commands", svg);
        Assert.DoesNotContain("InternalsVisibleTo Include=\"Lumyte.Graphics.Svg.Tests\"", Read("src/Graphics/Lumyte.Graphics.Drawing2D/Lumyte.Graphics.Drawing2D.csproj"));
    }
    /// <summary>Preserves category conditions on optional heavy UI test dependencies.</summary>
    [Fact]
    public void HeavyDirectReferencesAreIntegrationOnly()
    {
        string[] forbidden = ["Drawing2D.RenderGraph", "Graphics.Text.Parley", "UI.TextEditing.Parley", "Documentation.Runner"];
        foreach (string path in Files("tests/UI", "*.props", true))
        {
            foreach (XElement item in XDocument.Load(path).Descendants("ProjectReference"))
            {
                string target = item.Attribute("Include")!.Value;
                if (!forbidden.Any(n => target.Contains(n + "/", StringComparison.Ordinal))) { continue; }
                string folder = Path.GetFileName(Path.GetDirectoryName(path))!;
                if (folder == "Lumyte.UI.IntegrationTests" && target.Contains("Drawing2D.RenderGraph", StringComparison.Ordinal)) { continue; }
                string expected = "'$(LumyteTestCategory)' == 'Integration'";
                if (folder == "Lumyte.UI.TextEditing.Tests") { expected += " or '$(LumyteTestCategory)' == 'Gpu'"; }
                Assert.Equal(expected, item.Attribute("Condition")?.Value);
            }
        }
    }
    /// <summary>Preserves graph-free CPU and shared UI source inputs.</summary>
    [Fact]
    public void CpuInputsDoNotUseGraph()
    {
        foreach (string folder in Directory.EnumerateDirectories(FilePath("tests/UI")))
        {
            foreach (string lane in new[] { "Cpu", "Shared" })
            {
                foreach (string path in ExistingFiles(Path.Combine(folder, lane), "*.cs", true))
                {
                    if (Path.GetFileName(folder) != "Lumyte.UI.IntegrationTests") { Assert.DoesNotContain("using Lumyte.Graphics.Drawing2D.RenderGraph;", File.ReadAllText(path)); }
                }
            }
        }
    }
    /// <summary>Preserves managed hardware-free headless driver behavior.</summary>
    [Fact]
    public void HeadlessDriverIsManagedAndHardwareFree()
    {
        Assert.Equal(["../Lumyte.UI.Application/Lumyte.UI.Application.csproj"], References("src/UI/Lumyte.UI.Application.Headless/Lumyte.UI.Application.Headless.csproj"));
        Absent(Read("src/UI/Lumyte.UI.Application.Headless/HeadlessDriver.cs"), "CreateDevice(", "CreateWindow(", "DllImport", "LibraryImport", "Wgpu", "RenderGraph");
    }
    /// <summary>Preserves fake text connections.</summary>
    [Fact]
    public void FakeTextConnectionsDoNotConstructParley()
    {
        const string Folder = "tests/UI/Lumyte.UI.TextEditing.Tests";
        string source = Read(Folder + "/Shared/Abstraction/ConnectionTests.cs");
        Assert.Contains("Provider = layoutProvider ?? new LayoutProvider();", source); Assert.Contains("ITextInputService", source); Absent(source, "Parley", "File.OpenRead");
        Assert.True(File.Exists(FilePath(Folder + "/Cpu/Abstraction/ConnectionTests.cs"))); Assert.False(File.Exists(FilePath(Folder + "/Integration/ConnectionTests.cs")));
    }
    /// <summary>Preserves the small application integration smoke surface.</summary>
    [Fact]
    public void ApplicationHasOnlyThreeHappyPathSmokes()
    {
        string[] cases = Files("tests/UI/Lumyte.UI.Application.Tests/Integration", "*.cs", true).Where(p => ReadAbsolute(p).Contains("[Fact]", StringComparison.Ordinal) || ReadAbsolute(p).Contains("[Theory]", StringComparison.Ordinal)).ToArray();
        Assert.Equal(["AnimationHostTests.cs", "RecordingHostTests.cs"], cases.Select(p => Path.GetFileName(p)).Order(StringComparer.Ordinal));
        Assert.Equal(3, cases.Sum(p => Count(ReadAbsolute(p), "[Fact]")));
    }
    /// <summary>Preserves the managed sample adapter.</summary>
    [Fact]
    public void ManagedSampleAdapterHasNoRunnerOrNativeDriver()
    {
        const string Folder = "tests/UI/Lumyte.UI.IntegrationTests";
        Assert.Equal("Cpu", Xml(Folder + "/Lumyte.UI.EndToEnd.Tests.csproj").Descendants("LumyteTestCategory").First().Value);
        string props = Read(Folder + "/Lumyte.UI.Tests.props"); Assert.DoesNotContain("Documentation.Runner", props); Assert.Contains("Documentation.Declarations.targets", props);
        foreach (string path in Files(Folder + "/Cpu", "*.cs", false)) { Absent(ReadAbsolute(path), "Wgpu", "Parley", "LibraryImport", "DllImport", "CreateNative"); }
        Assert.Contains("new DispatchDevice()", Read(Folder + "/Cpu/GraphFrameTests.cs")); Assert.Contains("TestPlatform Platform", Read(Folder + "/Cpu/HostRoutingTests.cs"));
    }
    /// <summary>Preserves abstraction-only CPU recording fakes.</summary>
    [Fact]
    public void RecordingDeviceIsTheAbstractionOnlyFake()
    {
        foreach (string path in Files("tests/UI", "*.props", true)) { Assert.DoesNotContain("Lumyte.Graphics.BenchmarkDevice.csproj", ReadAbsolute(path)); }
        const string Folder = "tests/UI/Lumyte.UI.Application.Tests";
        Assert.Contains("Lumyte.Tests.Fake3D.csproj", Read(Folder + "/Lumyte.UI.Application.Tests.props"));
        foreach (string name in new[] { "PresenterProfilingTests.cs", "RetainedFrameLifetimeTests.cs" }) { Assert.Contains("new Fake3D(", Read(Folder + "/Cpu/" + name)); }
    }
    /// <summary>Preserves public drawing observations without friend access.</summary>
    [Fact]
    public void ChartsObserveDrawingWithoutFriendAccess()
    {
        Assert.DoesNotContain("InternalsVisibleTo Include=\"Lumyte.UI.Charts.Tests\"", Read("src/Graphics/Lumyte.Graphics.Drawing2D/Lumyte.Graphics.Drawing2D.csproj"));
        const string Folder = "tests/UI/Lumyte.UI.Charts.Tests";
        Assert.Contains("Lumyte.Tests.Fake2D.csproj", Read(Folder + "/Lumyte.UI.Charts.Tests.csproj"));
        foreach (string path in Files(Folder + "/Cpu", "*.cs", false)) { Absent(ReadAbsolute(path), ".Commands", "IDrawingSceneSource2D", "DrawingSceneEntry2D"); }
    }
    /// <summary>Preserves direct image-layer drawing.</summary>
    [Fact]
    public void ImageLayerCompositionUsesDirectDrawing()
    {
        const string Folder = "src/UI/Lumyte.UI.Application";
        string source = Read(Folder + "/UiImageLayerRenderer.cs"); Assert.Contains("DirectDrawingImageCompositor2D", source);
        Absent(source, "GraphicsPipelineSession", "DrawingPipelineBuilder2D", "DrawingPipelineResources2D", "Drawing2D.RenderGraph", "Graphics.Pipelines");
        Assert.DoesNotContain(References(Folder + "/Lumyte.UI.Application.csproj"), r => r.Contains("Drawing2D.RenderGraph", StringComparison.Ordinal));
        foreach (string path in Files(Folder, "*.cs", false)) { Assert.DoesNotContain("using Lumyte.Graphics.Pipelines;", ReadAbsolute(path)); }
    }
    /// <summary>Preserves separation of native video and fake CPU transport.</summary>
    [Fact]
    public void RealTextVideoIsSeparateFromFakeTransport()
    {
        const string Folder = "tests/UI/Lumyte.UI.TextEditing.Tests";
        Assert.Equal("Gpu", Xml(Folder + "/Lumyte.UI.TextEditing.Tests.Gpu.csproj").Descendants("LumyteTestCategory").First().Value);
        Assert.Contains("Lumyte.UI.TextEditing.Tests.Gpu.csproj", Read("Lumyte.slnx"));
        string native = Read(Folder + "/Gpu/VideoExecutionTests.cs"); Assert.Contains("ParleyTextEngine2D()", native); Assert.Contains("VulkanDevice.Create()", native);
        string shared = Read(Folder + "/Shared/Abstraction/EditingExecutionHandler.cs"); Absent(shared, "Vulkan", "Parley"); Assert.Contains("HttpMessageHandler", shared);
        Assert.True(File.Exists(FilePath(Folder + "/Cpu/Abstraction/DiagnosticExecutionTests.cs")));
    }
    /// <summary>Preserves integration-only WebView helper staging.</summary>
    [Fact]
    public void WebViewHelperIsStagedOnlyForIntegration()
    {
        XElement target = Xml("tests/UI/Lumyte.UI.WebView.Tests/Lumyte.UI.WebView.Tests.props").Descendants("Target").First(t => t.Attribute("Name")?.Value == "StagePublishedHelper");
        Assert.Equal("'$(LumyteTestCategory)' == 'Integration'", target.Attribute("Condition")?.Value);
    }
    /// <summary>Preserves abstraction-only fake input references.</summary>
    [Fact]
    public void FakeReferencesOnlyInputAbstractions()
    {
        Assert.Equal(["../../src/Input/Lumyte.Input.Abstractions/Lumyte.Input.Abstractions.csproj"], References("tests/Lumyte.Tests.FakeInput/Lumyte.Tests.FakeInput.csproj"));
        Absent(Read("tests/Lumyte.Tests.FakeInput/FakeInput.cs"), "Lumyte.Platform", "Lumyte.Windowing", "Lumyte.UI", "Lumyte.Graphics");
    }
    /// <summary>Preserves input contracts in CPU tests rather than UI end-to-end tests.</summary>
    [Fact]
    public void InputContractsAreCpuNotUiEndToEnd()
    {
        foreach (string name in new[] { "OrderedInputTests", "OrderedClockTests", "OrderedVirtualizationTests", "WindowActionTests", "WindowInspectionTests" })
        {
            string source = Read("tests/Input/Lumyte.Input.Advanced.Tests/Cpu/" + name + ".cs"); Assert.Contains("new FakeInput(", source); Absent(source, "OrderedFixture", "\"Execution\", \"Integration\"");
            Assert.False(File.Exists(FilePath("tests/UI/Lumyte.UI.IntegrationTests/" + name + ".cs")));
        }
        string props = Read("tests/Input/Lumyte.Input.Advanced.Tests/Lumyte.Input.Advanced.Tests.props");
        Assert.Contains("Lumyte.Tests.FakeInput.csproj", props); Absent(props, "Documentation.Runner", "UI.Application");
    }
    /// <summary>Preserves host-free CPU input dependencies.</summary>
    [Fact]
    public void MigratedInputCpuClosureHasNoUiOrGraph()
    {
        foreach (string name in Closure("tests/Input/Lumyte.Input.Advanced.Tests/Lumyte.Input.Advanced.Tests.csproj", allowShader: false))
        {
            foreach (string forbidden in new[] { "Lumyte.UI.", "Lumyte.Graphics.", "Lumyte.Platform.", "Lumyte.Windowing", "Lumyte.Documentation.Runner" }) { Assert.False(name.StartsWith(forbidden, StringComparison.Ordinal), name); }
        }
    }
    /// <summary>Preserves UI-specific window mapping outside common fake input.</summary>
    [Fact]
    public void WindowMappingStaysOutsideTheCommonFake()
    {
        string source = Read("tests/UI/Lumyte.UI.IntegrationTests/OrderedFixture.cs"); Assert.Contains("IWindowInputSource", source); Assert.Contains("FakeInput _input", source); Absent(source, "Queue<InputEventBatch>", "class Device");
    }
    /// <summary>Preserves actual managed acquisition buffering as a CPU subject.</summary>
    [Fact]
    public void ActualAcquisitionBufferIsACpuSubjectNotAFake()
    {
        const string Folder = "tests/Platform/Lumyte.Platform.Input.Tests";
        XDocument project = Xml(Folder + "/Lumyte.Platform.Input.Tests.csproj"); Assert.Equal("Cpu", project.Descendants("LumyteTestCategory").First().Value);
        Assert.Equal(["../../../src/Input/Lumyte.Input/Lumyte.Input.csproj", "../../../src/Platform/Lumyte.Platform.Abstractions/Lumyte.Platform.Abstractions.csproj"], References(Folder + "/Lumyte.Platform.Input.Tests.csproj"));
        Assert.Contains(project.Descendants("Compile"), c => c.Attribute("Include")?.Value == "../../../src/Platform/Shared/BufferedInputSource.cs");
        string source = Read(Folder + "/Cpu/BufferedAcquisitionTests.cs"); Assert.Contains("new BufferedInputSource(", source); Assert.DoesNotContain("new FakeInput(", source);
        Assert.False(File.Exists(FilePath("tests/UI/Lumyte.UI.IntegrationTests/BufferedAcquisitionTests.cs"))); Assert.Contains("tests/Platform/Lumyte.Platform.Input.Tests/Lumyte.Platform.Input.Tests.csproj", Read("Lumyte.slnx"));
    }
    /// <summary>Preserves fake input and CPU contract test registration.</summary>
    [Fact]
    public void FakeAndItsContractTestsAreRegistered()
    {
        foreach (string name in new[] { "Lumyte.Tests.FakeInput", "Lumyte.Tests.FakeInput.Tests" }) { Assert.Contains("tests/" + name + "/" + name + ".csproj", Read("Lumyte.slnx")); }
        Assert.Equal("Cpu", Xml("tests/Lumyte.Tests.FakeInput.Tests/Lumyte.Tests.FakeInput.Tests.csproj").Descendants("LumyteTestCategory").First().Value);
    }
    private static string FilePath(string relative) => Path.Combine(Repository.Root, relative.Replace('/', Path.DirectorySeparatorChar));
    private static string Read(string relative) => File.ReadAllText(FilePath(relative));
    private static string ReadAbsolute(string path) => File.ReadAllText(path);
    private static XDocument Xml(string relative) => XDocument.Load(FilePath(relative));
    private static string[] References(string relative) => Xml(relative).Descendants("ProjectReference").Select(p => p.Attribute("Include")!.Value).ToArray();
    private static IEnumerable<string> Files(string relative, string pattern, bool recursive) => ExistingFiles(FilePath(relative), pattern, recursive);
    private static IEnumerable<string> ExistingFiles(string path, string pattern, bool recursive) => Directory.Exists(path) ? Directory.EnumerateFiles(path, pattern, recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly) : [];
    private static void Absent(string actual, params string[] forbidden) { foreach (string value in forbidden) { Assert.DoesNotContain(value, actual); } }
    private static void Absent(IEnumerable<string> actual, params string[] forbidden) { foreach (string value in forbidden) { Assert.DoesNotContain(value, actual); } }
    private static int Count(string source, string value) => source.Split(value, StringSplitOptions.None).Length - 1;
    private static HashSet<string> Closure(string project, bool imports = true, bool skipVariableReferences = false, bool allowShader = true)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal); Visit(FilePath(project));
        return seen.Select(p => Path.GetFileNameWithoutExtension(p)).ToHashSet(StringComparer.Ordinal);
        void Visit(string file)
        {
            file = Path.GetFullPath(file);
            if (!seen.Add(file)) { return; }
            Assert.True(File.Exists(file), file);
            var document = XDocument.Load(file); string directory = Path.GetDirectoryName(file)!;
            if (imports)
            {
                foreach (XElement item in document.Descendants("Import"))
                {
                    string target = item.Attribute("Project")?.Value ?? "";
                    if (target.Length > 0 && !target.Contains('$')) { Visit(Path.Combine(directory, target)); }
                }
            }
            foreach (XElement item in document.Descendants("ProjectReference"))
            {
                string target = item.Attribute("Include")!.Value;
                if (target.Contains('$'))
                {
                    if (skipVariableReferences) { continue; }
                    Assert.True(allowShader, "Unresolved project reference: " + target); Assert.Equal("$(_LumyteShaderToolProject)", target); continue;
                }
                Visit(Path.Combine(directory, target));
            }
        }
    }
}
