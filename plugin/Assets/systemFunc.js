window.__invoke = function (methodName, argsJson) {
    var container = window.expression;
    if (!container || typeof container !== 'object') {
        throw new Error("window.expression is not defined");
    }

    var fn = container[methodName];
    if (typeof fn !== "function") {
        throw new Error("Method not found: " + methodName);
    }

    var args = JSON.parse(argsJson);
    if (!Array.isArray(args)) {
        args = [args];
    }

    return fn.apply(container, args);
};
