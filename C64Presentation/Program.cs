using System;
using C64Presentation.Slides;

#if !(SCENE_ENGINE || SCENE_ART || SCENE_DISK)
using C64Presentation.Slides.Part3;
#endif

namespace C64Presentation;

static class Program
{
    // The deck, in order. Each entry builds its slide when it is shown, so
    // only one slide's objects live on the heap at a time. Method groups,
    // no lambdas: the compiler names every lambda class <>c, and two of them
    // in one program collide.
#if SCENE_ENGINE
    static readonly Func<Slide>[] Slides = EngineGallery.Slides;
#elif SCENE_ART || SCENE_DISK
    // No deck: the art and disk scenes end in their own loops, and their
    // builds leave the slides out so that they fit (C64Presentation.csproj).
#else
    static readonly Func<Slide>[] Slides =
    [
        // 1-13 (Slides/Part1, and the passes slide): the hook, what it is, how it works (one loop
        // from C# to a running C64), built with this
        TitleSlide.Create,
        MachineSlide.Create,
        OrdinaryCSharpSlide.Create,
        WhatCompilesSlide.Create,
        PipelineSlide.Create,
        HelloSlides.CSharp,
        HelloSlides.Macros,
        HelloSlides.Full,
        HelloSlides.Optimized,
        PassesSlide.Create,
        HelloRunSlide.Create,
        BuiltWithThisSlide.Create,
        PromptSlide.Create,
        // 14-15 (Slides/Part2): the hard parts
        HardPartsSlide.Create,
        GcSlide.Create,
        // 16-21 (Slides/Part3): small and fast, testing, debugging, the close
        SmallAndFast.Section,
        HunchbackSlide.Create,
        Testing.TestsRunOn6502,
        Testing.PostSharpSwapsIt,
        DebuggerMock.Create,
        ThankYouSlide.Create,
    ];
#endif

    static void Main()
    {
#if SCENE_ART
        ArtScene.Run();   // art/ArtScene.cs: asset review pages
#endif
#if SCENE_DISK
        DiskScene.Run();  // art/DiskScene.cs: a picture loaded from the disk
#endif
#if !(SCENE_ART || SCENE_DISK)
        Presenter.Present(Slides);
#endif
    }
}
