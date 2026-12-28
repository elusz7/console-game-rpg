using ConsoleGame.Managers;

namespace ConsoleGameTests.Unit.ConsoleGame.Managers;

[TestClass]
[DoNotParallelize]
public class ConsoleTerminalTests
{
    [TestMethod]
    public void Write_WritesMessageToConsole()
    {
        // Arrange
        var originalOutput = Console.Out;
        using var writer = new StringWriter();

        try
        {
            Console.SetOut(writer);

            var terminal = new ConsoleTerminal();

            // Act
            terminal.Write("Test message");

            // Assert
            Assert.AreEqual("Test message", writer.ToString());
        }
        finally
        {
            Console.SetOut(originalOutput);
        }
    }

    [TestMethod]
    public void ReadLine_ReturnsConsoleInput()
    {
        // Arrange
        var originalInput = Console.In;
        using var reader = new StringReader("Test input");

        try
        {
            Console.SetIn(reader);

            var terminal = new ConsoleTerminal();

            // Act
            var result = terminal.ReadLine();

            // Assert
            Assert.AreEqual("Test input", result);
        }
        finally
        {
            Console.SetIn(originalInput);
        }
    }

    [TestMethod]
    public void ReadLine_EndOfInput_ReturnsNull()
    {
        // Arrange
        var originalInput = Console.In;
        using var reader = new StringReader(string.Empty);

        try
        {
            Console.SetIn(reader);

            var terminal = new ConsoleTerminal();

            // Act
            var result = terminal.ReadLine();

            // Assert
            Assert.IsNull(result);
        }
        finally
        {
            Console.SetIn(originalInput);
        }
    }

    [TestMethod]
    public void ReadLine_EmptyLine_ReturnsEmptyString()
    {
        // Arrange
        var originalInput = Console.In;
        using var reader = new StringReader(Environment.NewLine);

        try
        {
            Console.SetIn(reader);

            var terminal = new ConsoleTerminal();

            // Act
            var result = terminal.ReadLine();

            // Assert
            Assert.AreEqual(string.Empty, result);
        }
        finally
        {
            Console.SetIn(originalInput);
        }
    }

    [TestMethod]
    public void IsInputRedirected_MatchesConsoleCapability()
    {
        // Arrange
        var terminal = new ConsoleTerminal();

        // Act & Assert
        Assert.AreEqual(Console.IsInputRedirected, terminal.IsInputRedirected);
    }

    [TestMethod]
    public void IsOutputRedirected_MatchesConsoleCapability()
    {
        // Arrange
        var terminal = new ConsoleTerminal();

        // Act & Assert
        Assert.AreEqual(Console.IsOutputRedirected, terminal.IsOutputRedirected);
    }
}