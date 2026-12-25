import Foundation

public enum Names {
    private static let longest = 180

    /// A file name for a title that every one of his devices accepts, without the extension.
    public static func file(for title: String) -> String {
        var clean = ""
        for scalar in title.precomposedStringWithCanonicalMapping.unicodeScalars {
            switch scalar {
            case "/", "\\", ":", "|": clean.unicodeScalars.append("-")
            case "?", "*", "\"", "<", ">": continue
            case _ where scalar.value < 32 || scalar.value == 127: clean += " "
            default: clean.unicodeScalars.append(scalar)
            }
        }
        var name = ""
        for character in clean.split(separator: " ").joined(separator: " ") {
            guard name.utf8.count + character.utf8.count <= longest else { break }
            name.append(character)
        }
        name = name.trimmingCharacters(in: CharacterSet(charactersIn: ". "))
        return name.isEmpty ? "Untitled" : name
    }

    /// `name`, or `name 2`, `name 3` when it is taken.
    public static func free(_ name: String, taken: (String) -> Bool) -> String {
        guard taken(name) else { return name }
        return (2...).lazy.map { "\(name) \($0)" }.first { !taken($0) }!
    }
}
