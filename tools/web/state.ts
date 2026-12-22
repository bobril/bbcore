export interface CompilationResultMessage {
    fileName: string;
    isError: boolean;
    text: string;
    /// startLine, startCol, endLine, endCol all one based
    pos: [number, number, number, number];
}

export interface StackFrame {
    functionName?: string;
    args?: any[];
    fileName?: string;
    lineNumber?: number;
    columnNumber?: number;
}

export interface SuiteOrTest {
    isSuite: boolean;
    id: number;
    parentId: number;
    name: string;
    /// valid only for Test
    stack: StackFrame[] | null;
    skipped: boolean;
    failure: boolean;
    duration: number;
    failures: { message: string; stack: StackFrame[] }[];
    nested: SuiteOrTest[];
    logs: { message: string; stack: StackFrame[] }[];
}

export interface TestResultsHolder extends SuiteOrTest {
    userAgent: string;
    running: boolean;
    testsFailed: number;
    testsSkipped: number;
    testsFinished: number;
    totalTests: number;
}

export interface TestSvrState {
    agents: TestResultsHolder[];
}

export interface IAction {
    type: string;
    id: string;
}

export interface IActionCommand extends IAction {
    type: "command";
    enabled: boolean;
    name: string;
}

export interface IActionCombo extends IAction {
    type: "combo";
    label: string;
    selected: string;
    options: { id: string; name: string }[];
}

export const state = {
    connected: false,
    disconnected: false,
    reconnectDelay: 0,
    testSvrState: { agents: [] } as TestSvrState,
    testSvrDataVersion: 0,
    building: false,
    actions: [] as IAction[],
    liveReload: false,
    coverage: false,
    lastBuildResult: { errors: 0, warnings: 0, time: 0, messages: [] as CompilationResultMessage[] },
};
