AddCSLuaFile() ENT.Type="anim" ENT.Base="base_anim"
function ENT:Initialize() if SERVER then self:SetModel("models/items/boxsniperrounds.mdl") self:PhysicsInit(SOLID_VPHYSICS) self:SetMoveType(MOVETYPE_VPHYSICS) self:SetSolid(SOLID_VPHYSICS) end self.T=CurTime() end
function ENT:Think() if SERVER then for _,e in ipairs(ents.FindInSphere(self:GetPos(),40)) do if e:IsNPC() then print("BALL HIT",CurTime()) e:TakeDamage(50,self:GetOwner(),self) self:Remove() return end end end self:NextThink(CurTime()) return true end
function ENT:Draw() self:DrawModel() end
