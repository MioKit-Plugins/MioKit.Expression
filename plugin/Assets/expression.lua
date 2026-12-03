local expression = {}

function expression.add(...)
    local sum = 0
    for index = 1, select("#", ...) do
        sum = sum + select(index, ...)
    end
    return sum
end

function expression.multiply(...)
    local product = 1
    for index = 1, select("#", ...) do
        product = product * select(index, ...)
    end
    return product
end

function expression.avg(...)
    local count = select("#", ...)
    if count == 0 then return 0 end
    return expression.add(...) / count
end

function expression.maximum(...)
    return math.max(...)
end

function expression.minimum(...)
    return math.min(...)
end

function expression.factorial(n)
    assert(n >= 0, "factorial requires a non-negative number")
    local result = 1
    for index = 2, n do result = result * index end
    return result
end

function expression.fib(n)
    assert(n >= 0, "fib requires a non-negative number")
    if n <= 1 then return n end
    local previous, nextValue = 0, 1
    for index = 2, n do previous, nextValue = nextValue, previous + nextValue end
    return nextValue
end

function expression.isPrime(n)
    if n < 2 or n % 1 ~= 0 then return false end
    if n == 2 then return true end
    if n % 2 == 0 then return false end
    for divisor = 3, math.sqrt(n), 2 do
        if n % divisor == 0 then return false end
    end
    return true
end

local digits = "0123456789abcdefghijklmnopqrstuvwxyz"

function expression.toBase(number, base)
    base = base or 10
    assert(base >= 2 and base <= 36 and base % 1 == 0, "base must be an integer from 2 to 36")
    assert(math.abs(number) < math.huge, "toBase requires a finite number")
    if number == 0 then return "0" end
    if base == 10 then return tostring(number) end

    local sign = number < 0 and "-" or ""
    number = math.abs(number)
    local integer = math.floor(number)
    local fraction = number - integer
    local result = ""
    repeat
        local digit = integer % base + 1
        result = digits:sub(digit, digit) .. result
        integer = math.floor(integer / base)
    until integer == 0

    if fraction > 0 then
        result = result .. "."
        for index = 1, 53 do
            fraction = fraction * base
            local digit = math.floor(fraction)
            fraction = fraction - digit
            result = result .. digits:sub(digit + 1, digit + 1)
            if fraction == 0 then break end
        end
    end
    return sign .. result
end

function expression.fromBase(text, base)
    return tonumber(text, base)
end

function expression.roundTo(number, decimals)
    local factor = 10 ^ decimals
    return math.floor(number * factor + 0.5) / factor
end

function expression.percent(value, total)
    return value / total * 100
end

function expression.random(minimum, maximum)
    return math.random() * (maximum - minimum) + minimum
end

function expression.randomInt(minimum, maximum)
    return math.floor(math.random() * (maximum - minimum + 1)) + minimum
end

return expression
