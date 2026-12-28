local cols={Color(255,0,0),Color(255,150,0),Color(255,255,0),Color(0,255,0),Color(0,150,255),Color(150,0,255)}
local mat=Material("vgui/white")
function EFFECT:Init(d) self.StartPos=self:GetTracerShootPos(d:GetStart(),d:GetEntity(),d:GetAttachment()) self.EndPos=d:GetOrigin() self.Dir=self.EndPos-self.StartPos self.Die=CurTime()+0.3 self:SetRenderBoundsWS(self.StartPos,self.EndPos) end
function EFFECT:Think() return CurTime()<self.Die end
function EFFECT:Render()
  render.SetMaterial(mat)
  local up=Vector(0,0,1)
  for i,c in ipairs(cols) do local off=up*((3.5-i)*0.62) render.DrawBeam(self.StartPos+off,self.EndPos+off,0.66,0,1,c) end
end
