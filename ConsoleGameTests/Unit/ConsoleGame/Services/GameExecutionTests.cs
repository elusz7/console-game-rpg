using ConsoleGame.Exceptions;
using ConsoleGame.Services;
using Microsoft.Extensions.Logging;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
[DoNotParallelize] // Console.Out and Console.Error are process-wide.
public class GameExecutionTests
{
    private Mock<ILogger> _logger = null!;

    private const string FailureTemplate = "An unhandled exception terminated the game.";
    private const string UserMessage = "An unexpected error occurred. Please check the application logs.";

    [TestInitialize]
    public void Setup()
    {
        _logger = new Mock<ILogger>();
        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
    }

    private sealed record CapturedLog(LogLevel Level, string Template, Exception? Exception, EventId EventId);

    private List<CapturedLog> Logs() => _logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i =>
        {
            var state = ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value);
            return new CapturedLog((LogLevel)i.Arguments[0], (string)state["{OriginalFormat}"]!, (Exception?)i.Arguments[3], (EventId)i.Arguments[1]);
        }).ToList();

    private static (string StandardOutput, string StandardError) CaptureConsole(Action action)
    {
        var originalOutput = Console.Out;
        var originalError = Console.Error;
        using var output = new StringWriter();
        using var error = new StringWriter();

        try
        {
            Console.SetOut(output);
            Console.SetError(error);
            action();
            return (output.ToString(), error.ToString());
        }
        finally
        {
            Console.SetOut(originalOutput);
            Console.SetError(originalError);
        }
    }

    private void AssertNoLogging() => Assert.AreEqual(0, Logs().Count);

    private void AssertCriticalLog(Exception expectedException)
    {
        var logs = Logs();
        Assert.AreEqual(1, logs.Count, "Expected exactly one event for the unhandled exception.");
        var entry = logs.Single();
        Assert.AreEqual(LogLevel.Critical, entry.Level);
        Assert.AreEqual(FailureTemplate, entry.Template);
        Assert.AreSame(expectedException, entry.Exception);
    }

    [TestMethod]
    public void Run_SuccessfulExecution_ReturnsZeroAndInvokesActionExactlyOnce()
    {
        var executions = 0;
        var result = -1;

        var console = CaptureConsole(() => result = GameExecution.Run(() => executions++, _logger.Object));

        Assert.AreEqual(0, result);
        Assert.AreEqual(1, executions);
        Assert.AreEqual(string.Empty, console.StandardError);
        Assert.AreEqual(string.Empty, console.StandardOutput);
        AssertNoLogging();
    }

    [TestMethod]
    public void Run_SuccessfulExecution_PreservesNormalGameOutput()
    {
        var result = -1;

        var console = CaptureConsole(() => result = GameExecution.Run(() => Console.WriteLine("Game finished normally."), _logger.Object));

        Assert.AreEqual(0, result);
        Assert.AreEqual("Game finished normally." + Environment.NewLine, console.StandardOutput);
        Assert.AreEqual(string.Empty, console.StandardError);
        AssertNoLogging();
    }

    [TestMethod]
    public void Run_UnhandledException_ReturnsFailureCodeWithoutRetrying()
    {
        var executions = 0;
        var exception = new InvalidOperationException("Unexpected game failure.");
        var result = -1;

        CaptureConsole(() => result = GameExecution.Run(() =>
        {
            executions++;
            throw exception;
        }, _logger.Object));

        Assert.AreEqual(1, result);
        Assert.AreEqual(1, executions);
        AssertCriticalLog(exception);
    }

    [TestMethod]
    public void Run_UnhandledException_LogsCriticalWithOriginalException()
    {
        var inner = new InvalidOperationException("Original cause.");
        var exception = new ApplicationException("Unexpected game failure.", inner);

        CaptureConsole(() => GameExecution.Run(() => throw exception, _logger.Object));

        AssertCriticalLog(exception);
        Assert.AreSame(inner, Logs().Single().Exception!.InnerException);
    }

    [TestMethod]
    public void Run_UnhandledException_WritesGenericMessageToStandardErrorOnly()
    {
        var exception = new InvalidOperationException("Detailed internal error.");

        var console = CaptureConsole(() => GameExecution.Run(() => throw exception, _logger.Object));

        Assert.AreEqual(UserMessage + Environment.NewLine, console.StandardError);
        Assert.AreEqual(string.Empty, console.StandardOutput);
        AssertCriticalLog(exception);
    }

    [TestMethod]
    public void Run_UnhandledException_DoesNotExposeExceptionDetailsInConsoleMessage()
    {
        var exception = new InvalidOperationException("Internal details not intended for players.", new Exception("Private inner exception details."));

        var console = CaptureConsole(() => GameExecution.Run(() => throw exception, _logger.Object));

        Assert.AreEqual(UserMessage + Environment.NewLine, console.StandardError);
        Assert.IsFalse(console.StandardError.Contains(exception.Message, StringComparison.Ordinal));
        Assert.IsFalse(console.StandardError.Contains(exception.InnerException!.Message, StringComparison.Ordinal));
        Assert.IsFalse(console.StandardError.Contains(nameof(InvalidOperationException), StringComparison.Ordinal));
        AssertCriticalLog(exception);
    }

    [TestMethod]
    public void Run_OverflowException_IsHandledAtGameBoundary()
    {
        var exception = new OverflowException("Unexpected arithmetic overflow.");
        var result = -1;

        var console = CaptureConsole(() => result = GameExecution.Run(() => throw exception, _logger.Object));

        Assert.AreEqual(1, result);
        Assert.AreEqual(UserMessage + Environment.NewLine, console.StandardError);
        AssertCriticalLog(exception);
    }

    [TestMethod]
    public void Run_OperationCanceledException_IsHandledAsFailureUnderCurrentContract()
    {
        var exception = new OperationCanceledException("Game execution cancelled.");
        var result = -1;

        var console = CaptureConsole(() => result = GameExecution.Run(() => throw exception, _logger.Object));

        Assert.AreEqual(1, result);
        Assert.AreEqual(UserMessage + Environment.NewLine, console.StandardError);
        AssertCriticalLog(exception);
    }

    [TestMethod]
    public void Run_NullAction_ThrowsBeforeExecutionOrLogging()
    {
        var console = CaptureConsole(() =>
        {
            var error = Assert.ThrowsException<ArgumentNullException>(() => GameExecution.Run(null!, _logger.Object));
            Assert.AreEqual("runGame", error.ParamName);
        });

        Assert.AreEqual(string.Empty, console.StandardError);
        Assert.AreEqual(string.Empty, console.StandardOutput);
        AssertNoLogging();
    }

    [TestMethod]
    public void Run_NullLogger_ThrowsBeforeInvokingAction()
    {
        var executions = 0;

        var console = CaptureConsole(() =>
        {
            var error = Assert.ThrowsException<ArgumentNullException>(() => GameExecution.Run(() => executions++, null!));
            Assert.AreEqual("logger", error.ParamName);
        });

        Assert.AreEqual(0, executions);
        Assert.AreEqual(string.Empty, console.StandardError);
        Assert.AreEqual(string.Empty, console.StandardOutput);
        AssertNoLogging();
    }

    [TestMethod]
    public void Run_FailureThenSuccess_IndependentInvocationsDoNotLeakFailureState()
    {
        var exception = new InvalidOperationException("First run failed.");
        var outcomes = new List<int>();
        var executions = 0;

        var failureConsole = CaptureConsole(() => outcomes.Add(GameExecution.Run(() =>
        {
            executions++;
            throw exception;
        }, _logger.Object)));

        var successConsole = CaptureConsole(() => outcomes.Add(GameExecution.Run(() => executions++, _logger.Object)));

        CollectionAssert.AreEqual(new[] { 1, 0 }, outcomes.ToArray());
        Assert.AreEqual(2, executions);
        Assert.AreEqual(UserMessage + Environment.NewLine, failureConsole.StandardError);
        Assert.AreEqual(string.Empty, successConsole.StandardError);
        AssertCriticalLog(exception);
    }

    [TestMethod]
    public void Run_ConsecutiveFailures_LogEachOriginalExceptionExactlyOnce()
    {
        var first = new InvalidOperationException("First failure.");
        var second = new OverflowException("Second failure.");
        var outcomes = new List<int>();

        var console = CaptureConsole(() =>
        {
            outcomes.Add(GameExecution.Run(() => throw first, _logger.Object));
            outcomes.Add(GameExecution.Run(() => throw second, _logger.Object));
        });

        CollectionAssert.AreEqual(new[] { 1, 1 }, outcomes.ToArray());
        Assert.AreEqual(string.Concat(UserMessage, Environment.NewLine, UserMessage, Environment.NewLine), console.StandardError);

        var logs = Logs();
        Assert.AreEqual(2, logs.Count);
        Assert.IsTrue(logs.All(l => l is { Level: LogLevel.Critical, Template: FailureTemplate }));
        Assert.AreSame(first, logs[0].Exception);
        Assert.AreSame(second, logs[1].Exception);
    }
    [TestMethod]
    public void Run_InputClosed_ReturnsZeroWithoutUnexpectedError()
    {
        int result = -1;
        int executions = 0;
        var console = CaptureConsole(() => result = GameExecution.Run(() =>
        {
            executions++;
            throw new InputClosedException();
        }, _logger.Object));
        Assert.AreEqual(0, result);
        Assert.AreEqual(1, executions);
        Assert.AreEqual(string.Empty, console.StandardError);
        Assert.AreEqual(string.Empty, console.StandardOutput);
        var entry = Logs().Single();
        Assert.AreEqual(LogLevel.Information, entry.Level);
        Assert.AreEqual("Game ended because console input was closed.", entry.Template);
        Assert.IsNull(entry.Exception);
    }
}