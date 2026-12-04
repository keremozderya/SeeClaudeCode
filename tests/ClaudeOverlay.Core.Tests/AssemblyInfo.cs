// Texts.Current is process-wide; run test classes one at a time so a test that switches language
// can't change what another class sees.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
