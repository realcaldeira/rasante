import Foundation

/// Os apps do Mac, pelo nome que aparece na tela e pelo nome do arquivo ("Notas" e "Notes").
public struct InstalledApps: Sendable {
  private let urlsByName: [String: URL]

  public var names: [String] { Array(urlsByName.keys) }

  public init() {
    let folders = ["/Applications", "/Applications/Utilities", "/System/Applications", "/System/Applications/Utilities",
                   NSHomeDirectory() + "/Applications", NSHomeDirectory() + "/Applications/Chrome Apps.localized"]
    let files = FileManager.default
    var urls = [URL(filePath: "/System/Library/CoreServices/Finder.app")]
    func items(in folder: URL) -> [URL] { (try? files.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil)) ?? [] }
    for folder in folders.map({ URL(filePath: $0) }) {
      let found = items(in: folder)
      urls += found.filter { $0.pathExtension == "app" }
      // Alguns vêm numa pasta própria, como os do Setapp.
      urls += found.filter { !["app", "bundle"].contains($0.pathExtension) }.flatMap(items).filter { $0.pathExtension == "app" }
    }
    var urlsByName: [String: URL] = [:]
    for url in urls {
      let shownName = files.displayName(atPath: url.path).replacing(/\.app$/, with: "")
      for name in Self.portugueseNames(of: url) + [shownName, url.deletingPathExtension().lastPathComponent] where urlsByName[name] == nil {
        urlsByName[name] = url
      }
    }
    self.urlsByName = urlsByName
  }

  /// Lido direto do app: o nome que o sistema devolve segue o idioma de quem pergunta, não o de quem fala.
  private static func portugueseNames(of app: URL) -> [String] {
    let resources = app.appending(path: "Contents/Resources")
    var tables: [[String: Any]] = []
    if let all = NSDictionary(contentsOf: resources.appending(path: "InfoPlist.loctable")) as? [String: Any] {
      tables += ["pt_BR", "pt-BR", "pt"].compactMap { all[$0] as? [String: Any] }
    }
    for folder in ["pt-BR.lproj", "pt_BR.lproj", "pt.lproj"] {
      if let table = NSDictionary(contentsOf: resources.appending(path: "\(folder)/InfoPlist.strings")) as? [String: Any] { tables.append(table) }
    }
    return tables.flatMap { table in ["CFBundleDisplayName", "CFBundleName"].compactMap { table[$0] as? String } }
  }

  public func url(named name: String) -> URL? {
    urlsByName[name] ?? urlsByName.first { $0.key.compare(name, options: [.caseInsensitive, .diacriticInsensitive]) == .orderedSame }?.value
  }
}
