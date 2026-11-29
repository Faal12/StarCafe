using Xunit;

// The backend keeps its state in static classes, so tests must not run in parallel.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
