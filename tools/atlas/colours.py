"""The genre that colours a title. The same colours are in Finds.cs."""
import colorsys
H={"Horror":(.985,.75),"Thriller":(.93,.45),"Crime":(.05,.55),"War":(.12,.45),"Western":(.085,.8),"Science fiction":(.56,.8),"Superhero":(.62,.85),"Anime":(.88,.75),"Animation":(.13,.9),"Family":(.16,.75),"Comedy":(.145,.65),"Romance":(.95,.5),"Drama":(.7,.35),"Fantasy":(.76,.65),"Music":(.83,.65),"Documentary":(.45,.45),"History":(.1,.5),"Action":(.02,.8),"Adventure":(.38,.6),"Mystery":(.66,.6),"Film noir":(.6,.12),"Biography":(.5,.35),"Teen":(.3,.55),"Sport":(.33,.75),"Reality":(.2,.8),"Martial arts":(.0,.9),"Spy":(.52,.5)}
rank=["Anime","Western","Horror","Superhero","War","Science fiction","Film noir","Martial arts","Sport","Reality","Music","Animation","Fantasy","Documentary","Spy","Crime","Mystery","Adventure","Teen","Romance","Action","Biography","History","Thriller","Comedy","Family","Drama"]
def main(it,G):
    n={G[g][0] for g in it["gs"]}
    return next((r for r in rank if r in n),None)
def color(it,G,f):
    h,s=H.get(main(it,G),(.7,.1)); v=.35+.13*min(5,max(0,f-2.4)); r,g,b=colorsys.hsv_to_rgb(h,s,min(1,v)); return int(r*255),int(g*255),int(b*255)
