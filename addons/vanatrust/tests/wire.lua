-- What the addon sends, read as the server reads it. Nothing may go through the game's chat.
return function(said)
    AshitaCore.GetChatManager = function() error('sent through chat') end
    AshitaCore.GetPacketManager = function()
        return { AddOutgoingPacket = function(_, id, p)
            assert(id == 0xB5 and p[1] == 0xB5 and p[2] * 2 == #p and #p % 4 == 0 and #p <= 134, 'bad packet')
            assert(p[3] == 0 and p[4] == 0 and p[5] == 0 and p[6] == 0, 'not a plain say')
            local text = string.char(unpack(p, 7)):match('^[^%z]*')
            assert(#text > 0 and #text < #p - 6, 'no end to the text')
            said('/say ' .. text)
        end }
    end
end
