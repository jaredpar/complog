using Microsoft.VisualStudio.TestTools.UnitTesting;

// The suite runs serially. This preserves the behavior of the previous xUnit configuration, which
// disabled test parallelization at the assembly level. Serialized execution keeps the shared
// process-global analyzer load-context state and the expensive shared fixtures simple to reason
// about.
[assembly: DoNotParallelize]

