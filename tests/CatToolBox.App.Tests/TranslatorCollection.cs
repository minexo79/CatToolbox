namespace CatToolBox.App.Tests;

/// <summary>
/// Tests that load or switch languages change the one process-wide Translator. Many other tests expect nothing to be
/// loaded (they assert on the text key), so this collection never runs at the same time as anything else.
/// </summary>
[CollectionDefinition("Translator", DisableParallelization = true)]
public sealed class TranslatorCollection;
