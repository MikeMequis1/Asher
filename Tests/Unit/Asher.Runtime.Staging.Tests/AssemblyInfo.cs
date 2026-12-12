using Xunit;

// The staging core changes the process-wide current directory and installs process-wide hooks.
// Serializing the test collection keeps assertions deterministic.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
