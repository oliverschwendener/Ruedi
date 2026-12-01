import Foundation
import CoreText
let a=CommandLine.arguments
let url=URL(fileURLWithPath:a[1]) as CFURL
let descs=CTFontManagerCreateFontDescriptorsFromURL(url) as! [CTFontDescriptor]
var desc=descs[0]
let wght=Double(a[2])!
let wTag=0x77676874
desc=CTFontDescriptorCreateCopyWithAttributes(desc,[kCTFontVariationAttribute:[wTag:wght]] as CFDictionary)
let font=CTFontCreateWithFontDescriptor(desc,1000,nil)
var ch=Array(a[3].utf16); var g=[CGGlyph](repeating:0,count:ch.count)
CTFontGetGlyphsForCharacters(font,&ch,&g,ch.count)
let path=CTFontCreatePathForGlyph(font,g[0],nil)!
let bb=path.boundingBoxOfPath
var d=""
func f(_ p:CGPoint)->String{String(format:"%.1f %.1f",p.x,-p.y)}
path.applyWithBlock{ e in
  let p=e.pointee.points
  switch e.pointee.type{
  case .moveToPoint: d+="M"+f(p[0])
  case .addLineToPoint: d+="L"+f(p[0])
  case .addQuadCurveToPoint: d+="Q"+f(p[0])+" "+f(p[1])
  case .addCurveToPoint: d+="C"+f(p[0])+" "+f(p[1])+" "+f(p[2])
  case .closeSubpath: d+="Z"
  @unknown default: break}
}
print(String(format:"%.1f %.1f %.1f %.1f",bb.minX,-bb.maxY,bb.width,bb.height)+"|"+d)
