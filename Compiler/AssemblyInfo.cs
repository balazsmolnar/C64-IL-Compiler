// TestDebugger reuses CompilerMethodContext.GetLocalVariableReferencePosition/
// GetLocalVariableType (internal) instead of duplicating the local-variable
// address formula.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("TestDebugger")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Compiler.UnitTests")]
// SimpleEmulator.Test runs the 6502 image decoder on streams made by
// Compiler/ImageZx0.cs (internal).
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("SimpleEmulator.Test")]
